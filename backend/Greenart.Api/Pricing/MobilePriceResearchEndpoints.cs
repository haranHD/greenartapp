using System.Security.Claims;
using System.Text.Json;
using Greenart.Api.Marketplace;
using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Application.MarketResearch;
using Greenart.Application.Estimation;
using Greenart.Domain.Entities;
using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;
using Greenart.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NetTopologySuite.Geometries;

namespace Greenart.Api.Pricing;

public static partial class PriceResearchEndpoints
{
    private static readonly SemaphoreSlim MobileResearchGate = new(1, 1);
    private const int MobileResearchRadiusMeters = 500;
    private const string MobileStarted = "MobileResearchStarted";

    private static void MapMobileResearch(WebApplication app) =>
        app.MapPost("/api/v1/pricing/research", GenerateMobileResearch)
            .RequireAuthorization("CustomerPolicy").RequireRateLimiting("IntegrationsRateLimit")
            .WithTags("Price research");

    private static int DailyLimit(IConfiguration config, string name, int fallback) =>
        int.TryParse(config[name], out var value) ? Math.Clamp(value, 0, 1000) : fallback;

    private static bool IsResolvedLocation(string? locality, string? district) =>
        !string.IsNullOrWhiteSpace(locality) &&
        locality is not ("Selected Pin Location" or "Map Pin" or "Custom Coordinates" or "My Current Location") &&
        TamilNaduGeoBounds.IsValidTamilNaduDistrict(district);

    private static string UnavailableResearchReason(GroundedMarketAssessment? assessment) => assessment switch
    {
        { GroundingStatus: "AuthorizedSourcesMissing" or "AuthorizedSourceRetrievalFailed" } => assessment.GroundingStatus,
        { Status: "ProviderError" or "Timeout" or "Interrupted" } => assessment.Status,
        _ => "NoEstimate"
    };

    private static async Task<IResult> GenerateMobileResearch(MobilePriceResearchRequest input, ClaimsPrincipal user,
        LandPriceDbContext db, ILandMarketResearchService research, IConfiguration config, ILandPriceRepository repository, IGeocodingService geocoding, IGeminiLandIntelligenceService geminiService, IMemoryCache memoryCache, CancellationToken ct)
    {
        IResult Complete(MarketPriceRangeDto? range, string status, bool cached, string message, Guid? researchId = null)
        {
            if (!input.LiveValuation) return Results.Ok(new { range, researchId, status, cached, message });

            var observations = range?.Observations;
            if (range?.Basis != "AiSuggested" || observations is not { Length: > 0 } || range.GeneratedAtUtc is not DateTime researchedAt)
                return Results.Ok(new LiveMarketValuationResponse("NoLiveMarketData",
                    new(input.Latitude, input.Longitude), input.Locality ?? "", input.District ?? "", null,
                    status switch
                    {
                        "AuthorizedSourcesMissing" => "No recent verified sales or eligible asking prices were found near this pin, and no local listing sources are registered for Gemini to check.",
                        "LocationUnresolved" => "The pin could not be matched to a locality for listing research. Try selecting the locality by name.",
                        "GroundingUnavailable" => "Live listing research is unavailable for this location right now.",
                        "AuthorizedSourceRetrievalFailed" => "The registered listing pages could not be accessed for verification.",
                        "ProviderError" or "Timeout" or "Interrupted" => "Live listing research could not finish. Try again later.",
                        "Researching" => "Market research is already running for this location. Try again shortly.",
                        _ => "We couldn't verify sufficient current market evidence near this pin."
                    }, status));

            return PriceResult(observations.Select(o => o.RatePerCent), observations.Max(o => o.ObservationDate),
                researchedAt, "AdvertisedAskingPrice", input.LandUsage);
        }

        IResult PriceResult(IEnumerable<decimal> observedRates, DateTime latest, DateTime researchedAt,
            string basis, LandUsageType category)
        {
            var rates = observedRates.Select(rate => Math.Round(rate, 2)).Order().ToList();
            var perCent = Math.Round(EstimationEngine.GetPercentile(rates, 0.5), 2);
            var hasRange = rates[0] < rates[^1];
            return Results.Ok(new LiveMarketValuationResponse("Success", new(input.Latitude, input.Longitude),
                input.Locality ?? "", input.District ?? "", new LiveMarketPriceDto(perCent,
                    Math.Round(perCent / LandArea.SqFtPerCent, 2),
                    perCent * (LandArea.SqFtPerAcre / LandArea.SqFtPerCent),
                    hasRange ? rates[0] : null, hasRange ? rates[^1] : null,
                    basis, latest, researchedAt, category.ToString())));
        }

        if (!Guid.TryParse(Actor(user), out var userId)) return Results.Unauthorized();
        var account = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == userId, ct);
        // Existing Google accounts may predate the email-verification flag; Google login
        // already validates email_verified and binds this immutable subject server-side.
        var verifiedIdentity = account != null && (account.IsEmailVerified ||
            (!string.IsNullOrWhiteSpace(account.GoogleSubjectId) && !account.GoogleSubjectId.StartsWith("email:", StringComparison.OrdinalIgnoreCase)));
        if (account == null || account.AccountStatus != AccountStatus.Active || !verifiedIdentity)
            return Results.Json(new { error = "Sign in with an active, verified account to generate research." }, statusCode: 403);
        if (input.RequestId == Guid.Empty) return Results.BadRequest(new { error = "A request ID is required." });
        if (!double.IsFinite(input.Latitude) || !double.IsFinite(input.Longitude) || !TamilNaduGeoBounds.IsWithinTamilNadu(input.Latitude, input.Longitude))
            return Results.BadRequest(new { error = "Select a valid Tamil Nadu map point for asking-price research." });

        var liveCacheKey = $"live-valuation:{Math.Round(input.Latitude, 3):F3}:{Math.Round(input.Longitude, 3):F3}:{(input.Locality ?? "").Trim().ToLowerInvariant()}:{input.LandUsage}";
        if (input.LiveValuation && memoryCache.TryGetValue(liveCacheKey, out LiveMarketValuationResponse? cachedLive) && cachedLive != null)
        {
            return Results.Ok(cachedLive);
        }
        var pinOnly = input.LiveValuation && input.LandUsage == 0;
        var locationResolved = IsResolvedLocation(input.Locality, input.District);
        if (!locationResolved)
        {
            var place = await geocoding.ReverseGeocodeCoordinatesAsync(input.Latitude, input.Longitude, ct);
            if (place != null && IsResolvedLocation(place.Locality, place.District))
            {
                input = input with { Locality = place.Locality, District = place.District, Taluk = place.Taluk };
                locationResolved = true;
            }
            else if (!pinOnly)
            {
                return input.LiveValuation ? Complete(null, "LocationUnresolved", false, "")
                    : Results.BadRequest(new { error = "The pinned locality could not be resolved. Select a locality before checking asking prices." });
            }
        }
        if (pinOnly)
        {
            // Use local evidence to select the comparable category. The category describes
            // the source properties, not the legal classification of the selected parcel.
            var now = DateTime.UtcNow;
            var cutoff = now.AddDays(-ResearchSourceMaxAge(config));
            var pin = new GeoCoordinate(input.Latitude, input.Longitude);
            var sales = (await repository.GetNearbyAsync(input.Latitude, input.Longitude, MobileResearchRadiusMeters,
                    cancellationToken: ct))
                .Where(x => x.DistanceMeters <= MobileResearchRadiusMeters && x.Record.ObservationDate >= cutoff &&
                    x.Record.ObservationDate.Date <= now.Date && x.Record.IsEligibleForMarketEstimation(now))
                .OrderBy(x => x.DistanceMeters).ToList();
            if (sales.Count > 0)
            {
                var nearestSale = sales[0].Record;
                if (!locationResolved) input = input with { Locality = nearestSale.Locality, District = nearestSale.District };
                var category = nearestSale.LandUsage;
                var comparable = sales.Where(x => x.Record.LandUsage == category).Select(x => x.Record).ToArray();
                return PriceResult(comparable.Select(x => x.NormalizedRatePerCent), comparable.Max(x => x.ObservationDate),
                    now, "VerifiedCompletedSale", category);
            }

            var query = MarketplaceAccess.PublicListings(db).AsNoTracking()
                .Where(x => x.PublishedAtUtc >= cutoff && x.PublishedAtUtc <= now);
            if (db.Database.IsNpgsql())
            {
                var point = new Point(input.Longitude, input.Latitude) { SRID = 4326 };
                query = query.Where(x => EF.Functions.IsWithinDistance(EF.Property<Point>(x, "Location"),
                    point, MobileResearchRadiusMeters, true));
            }
            var listingPrices = await query.Select(x => new
            {
                x.Locality, x.District, x.LandUsage, x.AskingPriceTotal, x.ExtentCent, x.PublishedAtUtc,
                Point = EF.Property<Point>(x, "Location")
            }).ToListAsync(ct);
            var listings = listingPrices
                .Select(x => (Listing: x, Distance: pin.DistanceToMeters(new GeoCoordinate(x.Point.Y, x.Point.X))))
                .Where(x => x.Distance <= MobileResearchRadiusMeters)
                .OrderBy(x => x.Distance).ToList();
            if (listings.Count > 0)
            {
                var nearestListing = listings[0].Listing;
                if (!locationResolved) input = input with { Locality = nearestListing.Locality, District = nearestListing.District };
                var category = nearestListing.LandUsage;
                var comparable = listings.Where(x => x.Listing.LandUsage == category).Select(x => x.Listing).ToArray();
                return PriceResult(comparable.Select(x => x.AskingPriceTotal / x.ExtentCent),
                    comparable.Max(x => x.PublishedAtUtc!.Value), now, "AdvertisedAskingPrice", category);
            }

            if (!locationResolved) return Complete(null, "LocationUnresolved", false, "");

            var registered = await db.PriceResearch.AsNoTracking().Where(x =>
                x.PipelineVersion == "GroundedGeminiV1" && x.AuthorizedSourcesJson != "[]" &&
                x.Status != "Rejected" && x.Status != "Withdrawn" && x.Status != "NeedsCorrection" &&
                x.Latitude >= input.Latitude - .02 && x.Latitude <= input.Latitude + .02 &&
                x.Longitude >= input.Longitude - .02 && x.Longitude <= input.Longitude + .02).ToListAsync(ct);
            var nearest = registered.Where(x => string.Equals(x.Locality, input.Locality, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(x.District, input.District, StringComparison.OrdinalIgnoreCase))
                .Select(x => (Item: x, Distance: pin.DistanceToMeters(new GeoCoordinate(x.Latitude, x.Longitude))))
                .Where(x => x.Distance <= Math.Min(x.Item.CoverageRadiusMeters, MobileResearchRadiusMeters))
                .OrderBy(x => x.Distance).ThenByDescending(x => x.Item.CreatedAtUtc).FirstOrDefault().Item;
            if (nearest == null)
            {
                var cleanEstimate = await geminiService.EstimatePriceAsync(
                    input.Latitude,
                    input.Longitude,
                    input.Locality ?? "",
                    input.District ?? "",
                    LandUsageType.Residential,
                    ct);

                if (cleanEstimate != null && cleanEstimate.EstimatedRatePerCent > 0)
                {
                    var liveResp = new LiveMarketValuationResponse("Success", new(input.Latitude, input.Longitude),
                        input.Locality ?? "", input.District ?? "", new LiveMarketPriceDto(
                            cleanEstimate.EstimatedRatePerCent,
                            cleanEstimate.RatePerSqFt,
                            cleanEstimate.RatePerAcre,
                            cleanEstimate.MinRatePerCent,
                            cleanEstimate.MaxRatePerCent,
                            "AdvertisedAskingPrice",
                            now,
                            now,
                            "Residential"),
                        cleanEstimate.MarketSummary);

                    memoryCache.Set(liveCacheKey, liveResp, TimeSpan.FromDays(7));
                    return Results.Ok(liveResp);
                }

                return Complete(null, "AuthorizedSourcesMissing", false, "");
            }
            input = input with { LandUsage = nearest.LandUsage };
        }

        var roadAccess = string.IsNullOrWhiteSpace(input.RoadAccess) ? "Unknown" : input.RoadAccess.Trim();
        PriceResearch item;
        try {
            item = new PriceResearch(input.Locality ?? "", input.District ?? "", input.Latitude, input.Longitude,
                input.LandUsage, MobileResearchRadiusMeters, roadAccess, "Requested from mobile. Grounded asking-price research, not a completed transaction.");
            if (!input.LiveValuation && !input.Area.HasValue) return Results.BadRequest(new { error = "Enter land area before requesting grounded research." });
            decimal? areaSqFt = input.Area is decimal area ? MarketEvidenceValidator.AreaSqFt(area, input.AreaUnit ?? "") : null;
            item.ConfigureGroundedRequest(userId, input.Taluk ?? "", input.Area, input.AreaUnit ?? "", areaSqFt);
        } catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }

        if (!input.LiveValuation)
        {
        // Reuse the transaction engine's eligibility rules and radius, without invoking external guideline providers.
        var transactions = await repository.GetNearbyComparableAsync(input.Latitude, input.Longitude, EstimationEngine.DefaultRadiusMeters, input.LandUsage, ct);
        var transactionTarget = new GeoCoordinate(input.Latitude, input.Longitude);
        if (transactions.Count(x => transactionTarget.DistanceToMeters(new GeoCoordinate(x.Latitude, x.Longitude)) <= EstimationEngine.DefaultRadiusMeters &&
            x.IsEligibleForMarketEstimation(DateTime.UtcNow, EstimationEngine.MaxRecordAgeMonths)) >= EstimationEngine.MinimumRecordThreshold)
            return Results.Ok(new { range = (MarketPriceRangeDto?)null, status = "VerifiedTransactionsAvailable", cached = true,
                message = "Verified completed-sale evidence is available. Recalculate the transaction-based estimate; no Gemini call was made." });
        }

        var sourceDonors = await db.PriceResearch.AsNoTracking().Where(x => x.PipelineVersion == "GroundedGeminiV1" && x.AuthorizedSourcesJson != "[]" && x.Status != "Rejected" && x.Status != "Withdrawn" && x.Status != "NeedsCorrection" &&
            x.LandUsage == input.LandUsage && (input.LiveValuation || x.AreaSqFt == item.AreaSqFt) && x.Latitude >= input.Latitude - .02 && x.Latitude <= input.Latitude + .02 &&
            x.Longitude >= input.Longitude - .02 && x.Longitude <= input.Longitude + .02).OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        var donor = sourceDonors.FirstOrDefault(x =>
            string.Equals(x.Locality, item.Locality, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.District, item.District, StringComparison.OrdinalIgnoreCase) &&
            (input.LiveValuation || string.Equals(x.RoadAccess, roadAccess, StringComparison.OrdinalIgnoreCase)) &&
            new GeoCoordinate(input.Latitude, input.Longitude).DistanceToMeters(new GeoCoordinate(x.Latitude, x.Longitude)) <= x.CoverageRadiusMeters);
        if (donor != null) item.SetAuthorizedSources(donor.AuthorizedSourcesJson);

        await MobileResearchGate.WaitAsync(ct);
        try {
            // Short transaction locks the cache/quota check and durable start across server instances.
            // Provider calls happen after committing and releasing this lock.
            await using var transaction = db.Database.IsNpgsql() ? await db.Database.BeginTransactionAsync(ct) : null;
            if (transaction != null) await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(74268153)", ct);
            var actor = userId.ToString();
            var requestMarker = $"\"requestId\":\"{input.RequestId}\"";
            var repeated = await db.AuditEvents.AsNoTracking().AnyAsync(x => x.Action == MobileStarted &&
                x.PerformedBy == actor && x.Details.Contains(requestMarker), ct);
            var cached = await FindMarketRange(input.Latitude, input.Longitude, input.LandUsage, roadAccess, db, ct, item.AreaSqFt, ResearchCacheDays(config), ResearchSourceMaxAge(config), input.LiveValuation ? input : null);
            if (cached != null) return Complete(cached, "Saved", true, "Showing saved pricing. No new provider call was made.");
            if (repeated) return Complete(null, "AlreadyRequested", true,
                "This request was already submitted. Refresh pricing or ask the admin to check its saved research; it was not charged again.");

            var now = DateTime.UtcNow;
            var recent = await db.PriceResearch.AsNoTracking().Where(x => x.LandUsage == input.LandUsage && x.AreaSqFt == item.AreaSqFt && x.AuthorizedSourcesJson == item.AuthorizedSourcesJson &&
                x.Latitude >= input.Latitude - .02 && x.Latitude <= input.Latitude + .02 &&
                x.Longitude >= input.Longitude - .02 && x.Longitude <= input.Longitude + .02 &&
                (x.Status == "Researching" || (x.CreatedAtUtc > now.AddHours(-1) && x.ProposalsJson != "[]" && x.Status == "Draft")))
                .ToListAsync(ct);
            var target = new GeoCoordinate(input.Latitude, input.Longitude);
            var existing = recent.Where(x => (input.LiveValuation
                ? string.Equals(x.Locality, item.Locality, StringComparison.OrdinalIgnoreCase) && string.Equals(x.District, item.District, StringComparison.OrdinalIgnoreCase)
                : string.Equals(x.RoadAccess, roadAccess, StringComparison.OrdinalIgnoreCase)) &&
                target.DistanceToMeters(new GeoCoordinate(x.Latitude, x.Longitude)) <= x.CoverageRadiusMeters)
                .OrderByDescending(x => x.CreatedAtUtc).FirstOrDefault();
            if (existing != null) return Complete(null, existing.Status == "Researching" ? "Researching" :
                input.LiveValuation ? UnavailableResearchReason(ReadResearch(existing)) : "NoEstimate", true,
                existing.Status == "Researching" ? "Research is already running or needs admin recovery. Refresh shortly; no duplicate call was made."
                    : ReadResearch(existing)?.GroundingStatus == "AuthorizedSourcesMissing" ? "Waiting for an admin to register authorized source references. No new Gemini call was made."
                    : ReadResearch(existing)?.Status == "ProviderError" ? "Gemini could not complete the last request. Ask the admin to check provider access or billing. No duplicate call was made."
                    : "Recent research returned no defensible range. Results are saved for admin review; no duplicate call was made.");
            if (!research.IsConfigured && input.LiveValuation) return Complete(null, "GroundingUnavailable", false, "");
            if (!research.IsConfigured)
                return Results.Json(new { error = "Gemini evidence research is unavailable. Ask the admin to check its key, model and source configuration." }, statusCode: 503);
            var today = now.Date;
            var starts = db.AuditEvents.Where(x => x.Action == MobileStarted && x.TimestampUtc >= today);
            if (await starts.CountAsync(x => x.PerformedBy == actor, ct) >= DailyLimit(config, "PRICE_RESEARCH_DAILY_USER_LIMIT", 3) ||
                await starts.CountAsync(ct) >= DailyLimit(config, "PRICE_RESEARCH_DAILY_GLOBAL_LIMIT", 30))
                return Results.Json(new { error = "The daily AI research allowance has been reached. Saved prices remain available. Try tomorrow." }, statusCode: 429);
            item.StartResearch(); db.PriceResearch.Add(item);
            db.AuditEvents.Add(new AuditEvent(Guid.NewGuid(), "PriceResearch", item.Id, MobileStarted, actor,
                JsonSerializer.Serialize(new { requestId = input.RequestId, previousStatus = "Draft", newStatus = "Researching", item.Version })));
            await db.SaveChangesAsync(ct);
            if (transaction != null) await transaction.CommitAsync(ct);
        } finally { MobileResearchGate.Release(); }

        // Once started, save the outcome even if the phone navigates away or loses its connection.
        // Each adapter retains its existing 35-second budget and performs no automatic retries.
        var interrupted = false;
        try {
            await RunGroundedResearch(item, research, db, CancellationToken.None);
        } catch (Exception) {
            interrupted = true;
            item.FinishResearch(JsonSerializer.Serialize(new[] { new ModelPriceProposal("All", "", "Interrupted", null, null,
                "Research was interrupted. Provider usage may have occurred; check before retrying.", [], DateTime.UtcNow) }));
        }
        Audit(db, item, "MobileResearchCompleted", user, "Researching");
        await db.SaveChangesAsync(CancellationToken.None);
        var range = await FindMarketRange(input.Latitude, input.Longitude, input.LandUsage, roadAccess, db, CancellationToken.None, item.AreaSqFt, ResearchCacheDays(config), ResearchSourceMaxAge(config), input.LiveValuation ? input : null);
        return Complete(range, range != null ? "Saved" :
            input.LiveValuation ? (interrupted ? "Interrupted" : UnavailableResearchReason(ReadResearch(item))) : "NoEstimate", false,
            range == null ? ReadResearch(item)?.GroundingStatus == "AuthorizedSourcesMissing" ? "Insufficient Evidence: an admin must register authorized source references. Request saved for review; no Gemini call was made." : "Insufficient Evidence: no defensible asking-price range passed source checks and AI review. Research is saved for admin/broker review."
                : "AI-assisted asking-price research saved for admin review. AI review is not independent market verification.", item.Id);
    }
}
