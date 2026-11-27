using Greenart.Application.Common.Exceptions;
using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Domain.Entities;
using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;
using Greenart.Infrastructure.Persistence;
using Greenart.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NetTopologySuite.Geometries;

namespace Greenart.Api.Pricing;

internal sealed record AreaValuationRequest(double? Latitude, double? Longitude);
internal sealed record AreaRate(decimal PerCent, decimal PerSqFt, decimal PerAcre);
internal sealed record AreaCategoryResult(string Category, string Status, AreaRate? Central = null,
    AreaRate? Low = null, AreaRate? High = null, string? SourceCategory = null, string? Provider = null,
    DateTime? ResearchedUtc = null, DateTime? LastUpdatedUtc = null, DateTime? ExpiresUtc = null,
    object? Coverage = null, object? Sources = null, string? Reliability = null,
    string? Limitation = null, string? Origin = null);
internal sealed record AreaValuationResult(CoordinatesDto SelectedLocation, string? Locality,
    string? Taluk, string? District, string? State, AreaCategoryResult[] Categories,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool IsSynthetic = false);

internal sealed class AreaValuationService(LandPriceDbContext db, IGeocodingService geocoder, AreaValuationOptions options,
    ILandMarketResearchService provider, TavilyMarketPilot? tavily = null, TavilyLiveSourcePolicy? sourcePolicy = null)
{
    private static readonly SemaphoreSlim LiveResearchSlots = new(2, 2);

    internal static readonly LandUsageType[] Categories = [LandUsageType.Residential, LandUsageType.Commercial,
        LandUsageType.AgriculturalDry, LandUsageType.AgriculturalWet, LandUsageType.Industrial];

    public async Task<AreaValuationResult> Get(double lat, double lon, CancellationToken ct)
    {
        ReverseGeocodeResultDto? place = null;
        try { place = await geocoder.ResolveAdministrativeLocationAsync(lat, lon, ct); }
        catch (Exception e) when (e is GeocodingException or HttpRequestException ||
                                  e is OperationCanceledException && !ct.IsCancellationRequested) { }

        var now = DateTime.UtcNow;
        var location = new AreaMarketLocation
        {
            Latitude = lat, Longitude = lon, Locality = Label(place?.Locality, 180),
            Taluk = Label(place?.Taluk, 120), District = Label(place?.District, 100),
            State = Label(place?.State, 100), FirstSearchedUtc = now, LastSearchedUtc = now
        };
        AreaValuationResult Result(AreaCategoryResult[] categories) =>
            new(new(lat, lon), Display(place?.Locality, location.Locality), Display(place?.Taluk, location.Taluk),
                Display(place?.District, location.District), Display(place?.State, location.State), categories);

        if (options.TavilyPilotEnabled)
            return Result(await GetTavilyResearch(location, ct));
        if (!options.StorageAuthorized)
            return Result(await GetRequestOnly(location, ct));
        if (!db.Database.IsNpgsql())
            return Result(Categories.Select(c => Unavailable(c, "The valuation database is unavailable.")).ToArray());

        var point = new Point(lon, lat) { SRID = 4326 };
        var locations = db.AreaMarketLocations.Where(l => l.Locality == location.Locality &&
            l.Taluk == location.Taluk && l.District == location.District && l.State == location.State);
        var exact = locations.Where(l => l.Latitude == lat && l.Longitude == lon);
        var nearby = HasIdentity(location) && location.Taluk != ""
            ? locations.Where(l => EF.Functions.IsWithinDistance(EF.Property<Point>(l, "Location"), point, options.MaxRadius, true))
            : exact;

        var snapshots = await db.AreaMarketResearch.AsNoTracking().Include(x => x.Location)
            .Where(x => nearby.Any(l => l.Id == x.LocationId) && x.Status == "Available" &&
                x.InvalidatedUtc == null && x.ExpiresUtc > now && x.ResearchedUtc > now.AddDays(-options.CacheDays) &&
                x.MethodologyVersion == AreaValuationEvidence.Methodology)
            .OrderByDescending(x => x.CompletedUtc).ToListAsync(ct);
        var hits = new Dictionary<LandUsageType, AreaMarketResearch>();
        foreach (var group in snapshots.Where(x => SupportsPin(x, lat, lon, now, options)).GroupBy(x => x.Category))
        {
            var snapshot = group.First();
            var approved = (await AreaValuationWorker.Sources(db, snapshot, ct))
                .Select(s => s.Url).ToHashSet(StringComparer.Ordinal);
            if (AreaValuationEvidence.Read(snapshot).All(e => approved.Contains(e.Url)))
                hits.Add(group.Key, snapshot);
        }

        var pending = new Dictionary<LandUsageType, string>();
        var limitations = new Dictionary<LandUsageType, string>();
        var refreshBlock = !options.RefreshEnabled ? "Research refresh is disabled." :
            !provider.IsConfigured ? "The authorized research provider is not configured." :
            options.DailyCalls < 2 || options.MonthlyCalls < 2 ? "The research budget is disabled." : null;
        if (HasIdentity(location))
        {
            await using var transaction = await Lock(db, ct);
            var anchor = await exact.SingleOrDefaultAsync(ct);
            if (anchor == null && hits.Count == Categories.Length)
                anchor = await db.AreaMarketLocations.SingleAsync(x => x.Id == hits.Values.First().LocationId, ct);
            if (anchor == null)
            {
                anchor = location;
                db.AreaMarketLocations.Add(anchor);
            }
            if (anchor.LastSearchedUtc < now) anchor.LastSearchedUtc = now;
            anchor.SearchCount++;
            anchor.CategoryHits += hits.Count;
            anchor.CategoryMisses += Categories.Length - hits.Count;
            var jobs = await db.AreaMarketResearch.Where(j => j.LocationId == anchor.Id)
                .GroupBy(j => j.Category).Select(g => g.OrderByDescending(j => j.RequestedUtc).First()).ToListAsync(ct);
            if (refreshBlock == null && !await AreaValuationControl.Running(db, ct))
                refreshBlock = "Research refresh is paused.";
            var canQueue = refreshBlock == null;
            var nearbyPending = await db.AreaMarketResearch
                .Where(j => nearby.Any(l => l.Id == j.LocationId) &&
                    EF.Functions.IsWithinDistance(EF.Property<Point>(j.Location, "Location"), point, options.MaxRadius / 4, true) &&
                    (j.Status == "Queued" || j.Status == "Running"))
                .Select(j => j.Category).Distinct().ToListAsync(ct);
            foreach (var category in Categories.Where(c => canQueue && !hits.ContainsKey(c)))
            {
                var latest = jobs.Where(j => j.Category == category).OrderByDescending(j => j.RequestedUtc).FirstOrDefault();
                if (latest?.Status is "Queued" or "Running")
                    pending[category] = latest.Status;
                else if (nearbyPending.Contains(category))
                    pending[category] = "Queued";
                else if (latest == null)
                {
                    db.AreaMarketResearch.Add(NewJob(anchor, category, now, options.MaxRadius));
                    pending[category] = "Queued";
                }
                else if (latest.DueUtc <= now)
                    pending[category] = "Queued";
                else if (latest.Status == "Failed")
                    limitations[category] = latest.Failure switch
                    {
                        "AuthorizedSourcesMissing" => "There are too few authorized sources for this category.",
                        "InsufficientValidatedEvidence" or "InvalidProviderResponse" => "There is insufficient validated evidence for this category.",
                        _ => "Research could not complete. A retry is scheduled."
                    };
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        return Result(Categories.Select(c => hits.TryGetValue(c, out var hit) ? ToResult(hit) :
            pending.TryGetValue(c, out var status) ? new(c.ToString(), status, Limitation: "Research is pending.") :
            Unavailable(c, !HasIdentity(location) ? "Administrative location is incomplete." :
                refreshBlock ?? limitations.GetValueOrDefault(c) ?? "No current validated asking evidence is available.")).ToArray());
    }

    private async Task<AreaCategoryResult[]> GetRequestOnly(AreaMarketLocation location, CancellationToken ct)
    {
        AreaCategoryResult[] UnavailableAtPin(string reason) =>
            Categories.Select(c => Unavailable(c, reason)).ToArray();

        if (!options.LiveResearchAuthorized)
            return UnavailableAtPin("Live research is disabled.");
        if (!provider.IsConfigured)
            return UnavailableAtPin("The authorized research provider is not configured.");
        if (!HasIdentity(location))
            return UnavailableAtPin("Administrative location is incomplete.");
        if (!db.Database.IsNpgsql())
            return UnavailableAtPin("The authorized source registry is unavailable.");
        if (!await LiveResearchSlots.WaitAsync(0, ct))
            return UnavailableAtPin("Live research is busy. Try again shortly.");

        try
        {
            var jobs = new List<(AreaMarketResearch Job, AuthorizedMarketSourceInput[] Sources)>();
            foreach (var category in Categories)
            {
                var job = NewJob(location, category, DateTime.UtcNow, options.MaxRadius);
                jobs.Add((job, await AreaValuationWorker.Sources(db, job, ct, requestOnly: true)));
            }

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(110));
            var outcomes = await Task.WhenAll(jobs.Select(async entry =>
            {
                var (job, sources) = entry;
                if (sources.Length < 2) return (Result: (GroundedResearchOutcome?)null,
                    Reason: "There are too few authorized live sources for this category.");
                try
                {
                    var result = await provider.AnalyzeAsync(new(job.Id, location.Latitude, location.Longitude,
                        location.Locality, location.District, location.Taluk, job.Category, null, "",
                        job.RadiusMeters, "", $"State: {location.State}. Research date UTC: {job.RequestedUtc:yyyy-MM-dd}.",
                        sources, RequestOnly: true), deadline.Token);
                    return (Result: (GroundedResearchOutcome?)result, Reason: result.Research.Status switch
                    {
                        "Timeout" => "Live research timed out.",
                        "ProviderError" => "The live research provider could not complete the request.",
                        _ => "There is insufficient validated live evidence for this category."
                    });
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    return (Result: (GroundedResearchOutcome?)null, Reason: "Live research timed out.");
                }
                catch (HttpRequestException)
                {
                    return (Result: (GroundedResearchOutcome?)null, Reason: "The live research provider could not complete the request.");
                }
            }));
            ct.ThrowIfCancellationRequested();

            var results = new AreaCategoryResult[jobs.Count];
            for (var i = 0; i < jobs.Count; i++)
            {
                var job = jobs[i].Job;
                var (outcome, reason) = outcomes[i];
                var evidence = outcome == null ? [] : AreaValuationEvidence.Extract(job, outcome,
                    await AreaValuationWorker.Sources(db, job, ct, requestOnly: true), DateTime.UtcNow, options.SourceDays);

                if (evidence.Length == 0)
                {
                    results[i] = Unavailable(job.Category, reason);
                    continue;
                }

                results[i] = Available(job, evidence, AreaValuationEvidence.Median(evidence),
                    evidence[0].PerCent, evidence[^1].PerCent, job.RequestedUtc, DateTime.UtcNow, null, "Live");
            }
            return results;
        }
        finally { LiveResearchSlots.Release(); }
    }

    private async Task<AreaCategoryResult[]> GetTavilyResearch(AreaMarketLocation location, CancellationToken ct)
    {
        AreaCategoryResult[] UnavailableAtPin(string reason) => Categories.Select(c => Unavailable(c, reason)).ToArray();
        if (!options.LiveResearchAuthorized || tavily == null || sourcePolicy == null)
            return UnavailableAtPin("Live research is disabled.");
        if (!HasIdentity(location) || location.Locality.Length > 100 || location.Taluk.Length > 100)
            return UnavailableAtPin("Administrative location is incomplete.");
        if (!await LiveResearchSlots.WaitAsync(0, ct))
            return UnavailableAtPin("Live research is busy. Try again shortly.");

        try
        {
            var requested = DateTime.UtcNow;
            var result = await tavily.SearchAreaAsync(new(location.Latitude, location.Longitude,
                location.Locality, location.Taluk, location.District, "Tamil Nadu"), Categories, sourcePolicy.Read(), ct);
            var unavailable = result.Status switch
            {
                "NoPermittedMarketEvidence" => "Search found no usable sources with terms permitting temporary AI processing and aggregate price display.",
                "TavilyNotConfigured" => "Tavily Search is not configured.",
                "GeminiNotConfigured" or "NotConfigured" => "Gemini analysis is not configured.",
                "SearchScopeUnavailable" => "The configured source rules leave no usable search scope.",
                "Timeout" => "Live research timed out.",
                "RateLimited" => "The live research provider has reached a limit.",
                "Available" or "NoEligibleEvidence" => "There is insufficient validated asking-price evidence.",
                _ => "The live research provider could not complete the request."
            };
            var ranges = result.Ranges.ToDictionary(range => range.Category);
            return Categories.Select(category => ranges.TryGetValue(category, out var range) ? FormatAreaRange(range, requested) :
                Unavailable(category, unavailable)).ToArray();
        }
        finally { LiveResearchSlots.Release(); }
    }

    private static AreaCategoryResult FormatAreaRange(AreaMarketRange range, DateTime requested)
    {
        static AreaRate? Convert(PilotRate? rate) => rate == null ? null : new(rate.PerCent, rate.PerSqFt, rate.PerAcre);
        return new(range.Category.ToString(), "Available", Convert(range.Central), Convert(range.Low), Convert(range.High),
            AreaValuationEvidence.Basis, "Tavily + Gemini", requested, DateTime.UtcNow,
            Coverage: new { policy = "AreaLevelAskingRates", researchDate = range.ResearchDate },
            Sources: range.Sources.Select(source => new { source = source.Source, url = source.Url,
                observationDateUtc = (DateTime?)null, licenseUrl = source.LicenseUrl }).ToArray(),
            Reliability: range.Confidence, Limitation: range.Basis, Origin: "Live");
    }

    internal static AreaCategoryResult FormatTavilyMarket(LandUsageType category, PilotMarketResult market,
        DateTime requested, int radiusMeters, bool synthetic = false)
    {
        var locallyMatched = market.Evidence.Any(e => e.DistanceMeters == null);
        AreaRate? Convert(PilotRate? rate) => rate == null ? null : new(rate.PerCent, rate.PerSqFt, rate.PerAcre);
        return new(category.ToString(), "Available", Convert(market.Central), Convert(market.Low), Convert(market.High),
            AreaValuationEvidence.Basis, synthetic ? "Tavily and Gemini fixtures" : "Tavily + Gemini", requested, DateTime.UtcNow,
            Coverage: locallyMatched ? new { policy = "SameAdministrativeLocality" } :
                new { policy = "SameAdministrativeAreaAndEvidenceRadius", radiusMeters },
            Sources: market.Evidence.Select(e => new { source = synthetic ? "Synthetic listing" : new Uri(e.SourceUrl).IdnHost,
                url = e.SourceUrl, observationDateUtc = e.Date, originalPrice = e.AskingPriceInr, originalArea = e.Extent,
                originalAreaUnit = e.AreaUnit, perCent = e.Rate.PerCent }).ToArray(),
            Reliability: market.Confidence,
            Limitation: synthetic ? "Synthetic asking-price fixture for development testing only." :
                locallyMatched ? "Advertised asking evidence matched to the locality. Exact plot distance is unavailable." :
                    "Advertised asking evidence indicates approximate rates.", Origin: synthetic ? "Fixture" : "Live");
    }

    internal static bool SupportsPin(AreaMarketResearch row, double lat, double lon, DateTime now, AreaValuationOptions options)
    {
        var pin = new GeoCoordinate(lat, lon);
        var radius = Math.Min(row.RadiusMeters, options.MaxRadius);
        var sources = AreaValuationEvidence.Read(row);
        return row.CentralPerCent is > 0 && sources.Length >= 2 &&
            pin.DistanceToMeters(new(row.Location.Latitude, row.Location.Longitude)) <= radius &&
            sources.All(e => e.ObservationDateUtc.Date.AddDays(options.SourceDays + 1) > now &&
                pin.DistanceToMeters(new(e.Latitude, e.Longitude)) <= radius);
    }

    internal static AreaMarketResearch NewJob(AreaMarketLocation location, LandUsageType category,
        DateTime now, int radius, string? actor = null, int retry = 0) =>
        new() { Location = location, LocationId = location.Id, Category = category, RequestedUtc = now,
            DueUtc = now, RequestedBy = actor, Retry = retry, RadiusMeters = radius };

    internal static async Task<IDbContextTransaction> Lock(LandPriceDbContext db, CancellationToken ct)
    {
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(194620771)", ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private static AreaCategoryResult ToResult(AreaMarketResearch row) =>
        Available(row, AreaValuationEvidence.Read(row), row.CentralPerCent, row.LowPerCent, row.HighPerCent,
            row.ResearchedUtc, row.CompletedUtc, row.ExpiresUtc, "Cache");

    private static AreaCategoryResult Available(AreaMarketResearch row, AreaPriceEvidence[] evidence,
        decimal? central, decimal? low, decimal? high, DateTime? researched, DateTime? updated, DateTime? expiry, string origin) =>
        new(row.Category.ToString(), "Available", Rate(central), Rate(low), Rate(high),
            AreaValuationEvidence.Basis, "Gemini", researched, updated, expiry,
            new { row.RadiusMeters, policy = "SameAdministrativeAreaAndEvidenceRadius" },
            evidence.Select(e => new { e.Source, e.Url, e.ObservationDateUtc, e.OriginalPrice,
                e.OriginalArea, e.OriginalAreaUnit, e.PerCent }),
            "SourceCheckedAskingObservations", "Area-level asking evidence. Sale prices and legal land classification require separate evidence.", origin);

    private static AreaRate? Rate(decimal? perCent) => perCent is decimal rate
        ? new(rate, Math.Round(rate / LandArea.SqFtPerCent, 2), rate * 100m) : null;

    private static AreaCategoryResult Unavailable(LandUsageType c, string message) =>
        new(c.ToString(), "Unavailable", Limitation: message);

    private static bool HasIdentity(AreaMarketLocation l) =>
        l.Locality != "" && TamilNaduGeoBounds.IsValidTamilNaduDistrict(l.District) &&
        string.Equals(l.State.Replace(" ", ""), "TamilNadu", StringComparison.OrdinalIgnoreCase);

    private static string Label(string? value, int length) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > length ? "" : value.Trim().ToLowerInvariant();
    private static string? Display(string? original, string normalized) => normalized == "" ? null : original?.Trim();
}
