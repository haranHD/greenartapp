using System.Security.Claims;
using System.Text.Json;
using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Application.MarketResearch;
using Greenart.Domain.Entities;
using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;
using Greenart.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Pricing;

public static partial class PriceResearchEndpoints
{
    public static void MapPriceResearch(this WebApplication app,
        Func<string?, IConfiguration, ClaimsPrincipal?, bool> authorize)
    {
        MapMobileResearch(app);
        var admin = app.MapGroup("/api/v1/admin/price-research").WithTags("Price research")
            .AddEndpointFilter(async (context, next) =>
            {
                var http = context.HttpContext;
                if (!authorize(http.Request.Headers["X-Admin-Key"].FirstOrDefault(),
                    http.RequestServices.GetRequiredService<IConfiguration>(), http.User))
                    return Results.Unauthorized();
                try { return await next(context); }
                catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
                catch (InvalidOperationException e) { return Results.Conflict(new { error = e.Message }); }
                catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "This research changed. Reload before continuing." }); }
            });
        admin.MapGet("/providers", (ILandMarketResearchService service) => Results.Ok(new[] { new ResearchProviderStatus("Gemini extraction + source evidence review", service.IsConfigured) }));
        admin.MapGet("/", async (LandPriceDbContext db, string? district, string? taluk, string? village, int? landCategory,
            string? researchStatus, string? brokerStatus, DateTime? from, DateTime? to, CancellationToken ct) =>
        {
            var query = db.PriceResearch.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(district)) query = query.Where(x => x.District.ToLower().Contains(district.ToLower()));
            if (!string.IsNullOrWhiteSpace(taluk)) query = query.Where(x => x.Taluk.ToLower().Contains(taluk.ToLower()));
            if (!string.IsNullOrWhiteSpace(village)) query = query.Where(x => x.Locality.ToLower().Contains(village.ToLower()));
            if (landCategory.HasValue) query = query.Where(x => (int)x.LandUsage == landCategory.Value);
            if (!string.IsNullOrWhiteSpace(researchStatus)) query = query.Where(x => x.ResearchStatus == researchStatus);
            if (brokerStatus == "Reviewed") query = query.Where(x => x.BrokerReviewedAtUtc != null);
            if (brokerStatus == "Pending") query = query.Where(x => x.BrokerReviewedAtUtc == null);
            if (from.HasValue) query = query.Where(x => x.CreatedAtUtc >= DateTime.SpecifyKind(from.Value.Date, DateTimeKind.Utc));
            if (to.HasValue) query = query.Where(x => x.CreatedAtUtc < DateTime.SpecifyKind(to.Value.Date.AddDays(1), DateTimeKind.Utc));
            return Results.Ok((await query.OrderByDescending(x => x.CreatedAtUtc).Take(200).ToListAsync(ct)).Select(AdminDto));
        });
        MapResearchDetails(app, admin);
        admin.MapPost("/", async (CreatePriceResearchRequest input, LandPriceDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var item = new PriceResearch(input.Locality ?? "", input.District ?? "", input.Latitude, input.Longitude,
                input.LandUsage, input.CoverageRadiusMeters, input.RoadAccess ?? "", input.Context ?? "");
            decimal? areaSqFt = input.Area.HasValue ? MarketEvidenceValidator.AreaSqFt(input.Area.Value, input.AreaUnit ?? "") : null;
            item.ConfigureGroundedRequest(Guid.TryParse(Actor(user), out var requester) ? requester : null, input.Taluk ?? "", input.Area, input.AreaUnit ?? "", areaSqFt);
            db.PriceResearch.Add(item); Audit(db, item, "Created", user);
            await db.SaveChangesAsync(ct); return Results.Ok(AdminDto(item));
        });
        admin.MapPost("/{id:guid}/research", async (Guid id, ResearchVersionRequest input,
            LandPriceDbContext db, ILandMarketResearchService research, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var item = await db.PriceResearch.FindAsync([id], ct);
            if (item == null) return Results.NotFound();
            CheckVersion(item, input.Version);
            if (!research.IsConfigured) return Results.Conflict(new { error = "Grounded Gemini research is not configured. Broker opinion review remains available separately." });
            if (item.PipelineVersion != "GroundedGeminiV1") return Results.BadRequest(new { error = "Create a grounded research request before calling Gemini." });
            item.StartResearch(); Audit(db, item, "ResearchStarted", user, "Draft");
            await db.SaveChangesAsync(ct); // Optimistic concurrency prevents duplicate paid starts.
            try
            {
                await RunGroundedResearch(item, research, db, ct);
                Audit(db, item, "ResearchCompleted", user, "Researching");
                await db.SaveChangesAsync(CancellationToken.None);
                return Results.Ok(AdminDto(item));
            }
            catch (OperationCanceledException)
            {
                item.FinishResearch(JsonSerializer.Serialize(new[] { new ModelPriceProposal("All", "", "Interrupted", null, null,
                    "Request interrupted; provider usage may have occurred. No automatic retry was made.", [], DateTime.UtcNow) }));
                await db.SaveChangesAsync(CancellationToken.None);
                throw;
            }
        });
        admin.MapPost("/{id:guid}/recover", async (Guid id, ResearchVersionRequest input,
            LandPriceDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var item = await db.PriceResearch.FindAsync([id], ct);
            if (item == null) return Results.NotFound(); CheckVersion(item, input.Version);
            if (item.Status != "Researching" || item.ResearchStartedAtUtc > DateTime.UtcNow.AddMinutes(-2))
                return Results.Conflict(new { error = "Only research interrupted for more than two minutes can be recovered." });
            item.FinishResearch(JsonSerializer.Serialize(new[] { new ModelPriceProposal("All", "", "Interrupted", null, null,
                "Recovered after interruption. Provider usage may have occurred; check provider billing before running again.", [], DateTime.UtcNow) }));
            Audit(db, item, "Recovered", user); await db.SaveChangesAsync(ct); return Results.Ok(AdminDto(item));
        });
        admin.MapPost("/{id:guid}/broker-review", async (Guid id, DetailedBrokerReviewRequest input,
            LandPriceDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var item = await db.PriceResearch.FindAsync([id], ct);
            if (item == null) return Results.NotFound(); CheckVersion(item, input.Version);
            var before = item.Status;
            if (!string.IsNullOrWhiteSpace(input.EvidenceType) && input.EvidenceType != "BrokerMarketOpinion")
                return Results.BadRequest(new { error = "Broker opinions cannot be promoted to completed transactions. Attach transaction documents using the existing verified-transaction workflow." });
            var originalResearch = ReadResearch(item);
            var observation = new BrokerMarketObservation(item, item.Version, input.BrokerName ?? "", input.BrokerId ?? "", input.ContactReference ?? "",
                input.BrokerLocality ?? item.Locality, input.Evidence ?? "", input.Familiarity ?? "NotProvided", input.DocumentReference ?? "",
                input.LowPerCent, input.TypicalPerCent, input.HighPerCent, input.ObservedAtUtc,
                originalResearch?.Status == "PassedEvidenceReview" ? originalResearch.TypicalPerCent : null, Actor(user), input.LandCategory);
            item.RecordBrokerReview(input.BrokerName ?? "", input.Evidence ?? "", input.ObservationCount, input.LowPerCent, input.HighPerCent, input.ObservedAtUtc);
            db.BrokerMarketObservations.Add(observation);
            Audit(db, item, "BrokerReviewed", user, before); await db.SaveChangesAsync(ct); return Results.Ok(AdminDto(item));
        });
        admin.MapPost("/{id:guid}/decision", async (Guid id, PriceApprovalRequest input,
            LandPriceDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var item = await db.PriceResearch.FindAsync([id], ct);
            if (item == null) return Results.NotFound(); CheckVersion(item, input.Version);
            var actor = Actor(user); var previous = item.Status;
            switch (input.Action)
            {
                case "Approve": item.Approve(input.LowPerCent, input.HighPerCent, input.ValidUntilUtc, input.Notes ?? "", actor); break;
                case "Reject": item.Reject(input.Notes ?? "", actor); break;
                case "RequestCorrection": item.RequestCorrection(input.Notes ?? "", actor); break;
                case "InsufficientEvidence": item.MarkInsufficient(input.Notes ?? "", actor); break;
                case "Withdraw": item.Withdraw(input.Notes ?? "", actor); break;
                default: return Results.BadRequest(new { error = "Action must be Approve, Reject, Withdraw, RequestCorrection or InsufficientEvidence." });
            }
            var broker = await db.BrokerMarketObservations.Where(x => x.ResearchId == item.Id).OrderByDescending(x => x.AssessmentDateUtc).FirstOrDefaultAsync(ct);
            if (broker != null && (input.Action is "Approve" or "Reject" or "Withdraw" or "RequestCorrection"))
                broker.Decide(input.Action == "RequestCorrection" ? "NeedsCorrection" : input.Action == "Approve" ? "Approved" : input.Action == "Reject" ? "Rejected" : "Withdrawn", actor);
            Audit(db, item, input.Action, user, previous); await db.SaveChangesAsync(ct); return Results.Ok(AdminDto(item));
        });

        app.MapGet("/api/v1/pricing/broker-range", (double latitude, double longitude, LandUsageType landUsage) =>
            UnavailableRange(latitude, longitude, landUsage))
            .WithTags("Price research").RequireRateLimiting("EstimatesRateLimit");

        app.MapGet("/api/v1/pricing/market-range", (double latitude, double longitude, LandUsageType landUsage,
            decimal? area, string? areaUnit) =>
        {
            try
            {
                if (area.HasValue) MarketEvidenceValidator.AreaSqFt(area.Value, areaUnit ?? "");
            }
            catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }

            return UnavailableRange(latitude, longitude, landUsage);
        }).WithTags("Price research").RequireRateLimiting("EstimatesRateLimit");
    }

    private static IResult UnavailableRange(double latitude, double longitude, LandUsageType landUsage)
    {
        if (!double.IsFinite(latitude) || !double.IsFinite(longitude) ||
            !TamilNaduGeoBounds.IsWithinIndia(latitude, longitude) || !Enum.IsDefined(landUsage))
            return Results.BadRequest(new { error = "Valid India coordinates and land type are required." });

        return Results.Ok(new { range = (MarketPriceRangeDto?)null, status = "NoLiveMarketData",
            message = PricingAvailability.Message });
    }

    private static void CheckVersion(PriceResearch item, Guid version)
    {
        if (version != item.Version) throw new InvalidOperationException("This research changed. Reload before continuing.");
    }
    private static string Actor(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "AdminKey";
    private static void Audit(LandPriceDbContext db, PriceResearch item, string action, ClaimsPrincipal user, string? previousStatus = null) =>
        db.AuditEvents.Add(new AuditEvent(Guid.NewGuid(), "PriceResearch", item.Id, action, Actor(user),
            JsonSerializer.Serialize(new { previousStatus, newStatus = item.Status, item.Version, item.LowPerCent, item.HighPerCent, item.ReviewNotes })));
    private static object AdminDto(PriceResearch item) => new
    {
        item.Id,
        item.Version,
        item.Locality,
        item.District,
        item.Taluk,
        item.InputArea,
        item.InputAreaUnit,
        item.AreaSqFt,
        item.PipelineVersion,
        item.ResearchStatus,
        item.AiReviewStatus,
        item.SupersedesResearchId,
        AuthorizedSources = ReadAuthorizedSources(item),
        Research = ReadResearch(item),
        EvidenceReview = ReadReview(item),
        item.Latitude,
        item.Longitude,
        item.LandUsage,
        item.CoverageRadiusMeters,
        item.RoadAccess,
        item.Context,
        item.Status,
        Proposals = JsonSerializer.Deserialize<ModelPriceProposal[]>(item.ProposalsJson),
        item.BrokerName,
        item.BrokerEvidence,
        item.BrokerLowPerCent,
        item.BrokerHighPerCent,
        item.ObservationCount,
        item.LowPerCent,
        item.HighPerCent,
        item.BrokerReviewedAtUtc,
        item.ApprovedAtUtc,
        item.ValidUntilUtc,
        item.ReviewNotes,
        item.ReviewedBy,
        item.CreatedAtUtc
    };
}
