using System.Security.Claims;
using Greenart.Api.Marketplace;
using Greenart.Domain.Entities;
using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;
using Greenart.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Pricing;

internal static class AreaValuationEndpoints
{
    internal const string Path = "/api/v1/estimates/area-market";

    internal static async Task<IResult> Respond(AreaValuationRequest input, HttpContext http,
        Func<double, double, CancellationToken, Task<AreaValuationResult>> get, CancellationToken ct)
    {
        if (input.Latitude is not double lat || input.Longitude is not double lon ||
            !double.IsFinite(lat) || !double.IsFinite(lon) || !TamilNaduGeoBounds.IsWithinTamilNadu(lat, lon))
            return Results.BadRequest(new { error = "Select a valid Tamil Nadu map point." });
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(await get(lat, lon, ct));
    }

    internal static void MapAreaValuation(this WebApplication app)
    {
        app.MapPost(Path, (AreaValuationRequest input, AreaValuationService service, HttpContext http, CancellationToken ct) =>
            Respond(input, http, service.Get, ct))
          .RequireAuthorization("CustomerPolicy").RequireRateLimiting("EstimatesRateLimit")
          .AddEndpointFilter(async (context, next) =>
          {
              var http = context.HttpContext;
              var db = http.RequestServices.GetRequiredService<LandPriceDbContext>();
              return await MarketplaceAccess.ActiveUser(db, MarketplaceAccess.UserId(http.User), http.RequestAborted) != null
                  ? await next(context) : Results.Forbid();
          }).WithTags("Area valuation");

        var admin = app.MapGroup("/api/v1/admin/area-market").RequireAuthorization("AdministratorPolicy")
            .AddEndpointFilter(async (context, next) =>
            {
                var http = context.HttpContext;
                var db = http.RequestServices.GetRequiredService<LandPriceDbContext>();
                if (!await MarketplaceAccess.IsActiveAdministrator(db, MarketplaceAccess.UserId(http.User), http.RequestAborted))
                    return Results.Forbid();
                return await next(context);
            }).WithTags("Area valuation administration");

        admin.MapGet("/locations", async (LandPriceDbContext db, int? offset, CancellationToken ct) =>
            Results.Ok(await db.AreaMarketLocations.AsNoTracking().OrderByDescending(x => x.LastSearchedUtc)
                .ThenBy(x => x.Id).Skip(Math.Clamp(offset ?? 0, 0, 100_000)).Take(50).ToListAsync(ct)));
        admin.MapGet("/locations/{id:guid}/research", async (Guid id, LandPriceDbContext db, int? offset, CancellationToken ct) =>
            Results.Ok(await db.AreaMarketResearch.AsNoTracking().Where(x => x.LocationId == id)
                .OrderByDescending(x => x.RequestedUtc).ThenBy(x => x.Id)
                .Skip(Math.Clamp(offset ?? 0, 0, 100_000)).Take(50).ToListAsync(ct)));
        admin.MapGet("/research/{id:guid}/evidence", async (Guid id, LandPriceDbContext db, CancellationToken ct) =>
        {
            var job = await db.AreaMarketResearch.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
            return job == null ? Results.NotFound() : Results.Ok(AreaValuationEvidence.Read(job));
        });
        admin.MapGet("/usage", async (LandPriceDbContext db, AreaValuationOptions options, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var month = now.Date.AddDays(1 - now.Day);
            var calls = db.AreaMarketResearch.Where(j => j.StartedUtc >= month);
            return Results.Ok(new
            {
                persistenceAuthorized = options.StorageAuthorized,
                refreshEnabled = options.RefreshEnabled && await AreaValuationControl.Running(db, ct),
                dailyLimit = options.DailyCalls, monthlyLimit = options.MonthlyCalls,
                dailyReserved = await calls.Where(j => j.StartedUtc >= now.Date).SumAsync(j => (long)j.ReservedCalls, ct),
                monthlyReserved = await calls.SumAsync(j => (long)j.ReservedCalls, ct),
                monthlyProviderCalls = await calls.SumAsync(j => (long)j.ProviderCalls, ct),
                monthlyReportedTokens = await calls.SumAsync(j => (long)j.Tokens, ct),
                failures = await db.AreaMarketResearch.CountAsync(j => j.Status == "Failed", ct),
                expired = await db.AreaMarketResearch.CountAsync(j => j.Status == "Available" && j.ExpiresUtc <= now, ct),
                queued = await db.AreaMarketResearch.CountAsync(j => j.Status == "Queued", ct),
                overdue = await db.AreaMarketResearch.CountAsync(j => j.Status != "Running" && j.DueUtc <= now &&
                    !db.AreaMarketResearch.Any(newer => newer.LocationId == j.LocationId && newer.Category == j.Category &&
                        (newer.RequestedUtc > j.RequestedUtc || newer.Status == "Running")), ct),
                searched = await db.AreaMarketLocations.SumAsync(l => l.SearchCount, ct),
                categoryHits = await db.AreaMarketLocations.SumAsync(l => l.CategoryHits, ct),
                categoryMisses = await db.AreaMarketLocations.SumAsync(l => l.CategoryMisses, ct)
            });
        });
        admin.MapPut("/refresh", async (RefreshControl request, ClaimsPrincipal user, LandPriceDbContext db, CancellationToken ct) =>
        {
            await using var transaction = await AreaValuationService.Lock(db, ct);
            AreaValuationControl.Write(db, request.Enabled, MarketplaceAccess.UserId(user));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Ok(request);
        });
        admin.MapPost("/locations/{id:guid}/refresh", async (Guid id, LandUsageType? category, ClaimsPrincipal user,
            LandPriceDbContext db, AreaValuationOptions options, CancellationToken ct) =>
        {
            if (category.HasValue && !AreaValuationService.Categories.Contains(category.Value))
                return Results.BadRequest(new { error = "Unsupported category." });
            await using var transaction = await AreaValuationService.Lock(db, ct);
            if (!options.StorageAuthorized || !options.RefreshEnabled || !await AreaValuationControl.Running(db, ct))
                return Results.Conflict(new { error = "Research is disabled." });
            var anchor = await db.AreaMarketLocations.FindAsync([id], ct);
            if (anchor == null) return Results.NotFound();
            var active = await db.AreaMarketResearch.Where(j => j.LocationId == id &&
                (j.Status == "Queued" || j.Status == "Running")).Select(j => j.Category).ToListAsync(ct);
            var now = DateTime.UtcNow;
            var actor = MarketplaceAccess.UserId(user);
            var jobs = AreaValuationService.Categories.Where(c => (!category.HasValue || c == category) && !active.Contains(c))
                .Select(c => AreaValuationService.NewJob(anchor, c, now, options.MaxRadius, actor.ToString())).ToArray();
            db.AreaMarketResearch.AddRange(jobs);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Accepted(value: new { queued = jobs.Select(j => j.Id).ToArray() });
        });
        admin.MapPost("/research/{id:guid}/invalidate", async (Guid id, Invalidation request, ClaimsPrincipal user,
            LandPriceDbContext db, CancellationToken ct) =>
        {
            var reason = request.Reason?.Trim();
            if (reason is null || reason.Length is < 5 or > 500)
                return Results.BadRequest(new { error = "Provide a reason of 5 to 500 characters." });
            await using var transaction = await AreaValuationService.Lock(db, ct);
            var job = await db.AreaMarketResearch.FindAsync([id], ct);
            if (job == null || job.Status != "Available") return Results.NotFound();
            var now = DateTime.UtcNow;
            // Prevent older results for the same anchor and category from resurfacing.
            await db.AreaMarketResearch.Where(j => j.LocationId == job.LocationId && j.Category == job.Category &&
                j.Status == "Available" && j.RequestedUtc <= job.RequestedUtc && j.InvalidatedUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.InvalidatedUtc, now).SetProperty(j => j.DueUtc, now), ct);
            db.AuditEvents.Add(new AuditEvent(Guid.NewGuid(), nameof(AreaMarketResearch), id, "SnapshotInvalidated",
                MarketplaceAccess.UserId(user).ToString(), reason));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.NoContent();
        });
    }

    private sealed record RefreshControl(bool Enabled);
    private sealed record Invalidation(string? Reason);
}

internal static class AreaValuationControl
{
    public static async Task<bool> Running(LandPriceDbContext db, CancellationToken ct) =>
        await db.AuditEvents.Where(x => x.EntityType == "AreaMarketControl" && x.Action == "RefreshSetting")
            .OrderByDescending(x => x.TimestampUtc).ThenByDescending(x => x.Id)
            .Select(x => x.Details).FirstOrDefaultAsync(ct) != "Paused";

    public static void Write(LandPriceDbContext db, bool enabled, Guid actor) =>
        db.AuditEvents.Add(new AuditEvent(Guid.NewGuid(), "AreaMarketControl", null, "RefreshSetting",
            actor.ToString(), enabled ? "Enabled" : "Paused"));
}
