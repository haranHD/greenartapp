using System.Text.Json;
using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Application.MarketResearch;
using Greenart.Domain.Entities;
using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;
using Greenart.Infrastructure.Persistence;
using Greenart.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Greenart.Api.Pricing;

internal sealed class AreaValuationWorker(IServiceScopeFactory scopes, AreaValuationOptions options,
    ILogger<AreaValuationWorker> log) : BackgroundService
{
    private const int CallReservation = 2;
    private const int MaxRetries = 3;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!options.StorageAuthorized || !options.RefreshEnabled) continue;
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<LandPriceDbContext>();
                var provider = scope.ServiceProvider.GetRequiredService<ILandMarketResearchService>();
                if (db.Database.IsNpgsql() && provider.IsConfigured)
                    await ProcessOne(db, provider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { log.LogWarning("Area valuation refresh failed ({ErrorType}).", e.GetType().Name); }
        }
    }

    internal async Task ProcessOne(LandPriceDbContext db, ILandMarketResearchService provider, CancellationToken ct)
    {
        if (!options.StorageAuthorized || !options.RefreshEnabled || !provider.IsConfigured) return;
        DateTime now;
        AreaMarketResearch? job;
        AuthorizedMarketSourceInput[] sources;
        await using (var transaction = await AreaValuationService.Lock(db, ct))
        {
            if (!await AreaValuationControl.Running(db, ct)) return;
            now = DateTime.UtcNow;
            var abandoned = await db.AreaMarketResearch.Where(j => j.Status == "Running" && j.LeaseExpiresUtc <= now)
                .OrderBy(j => j.LeaseExpiresUtc).Take(100).ToListAsync(ct);
            foreach (var old in abandoned) Fail(old, now, "Interrupted", retry: true);
            await db.SaveChangesAsync(ct);

            var day = now.Date;
            var month = day.AddDays(1 - day.Day);
            var usage = db.AreaMarketResearch.Where(j => j.StartedUtc >= month);
            var daily = await usage.Where(j => j.StartedUtc >= day).SumAsync(j => (long)j.ReservedCalls, ct);
            var monthly = await usage.SumAsync(j => (long)j.ReservedCalls, ct);
            if (daily + CallReservation > options.DailyCalls || monthly + CallReservation > options.MonthlyCalls)
            {
                await transaction.CommitAsync(ct);
                return;
            }

            job = await db.AreaMarketResearch.Include(j => j.Location)
                .Where(j => j.DueUtc <= now && j.Status != "Running" &&
                    !db.AreaMarketResearch.Any(newer => newer.LocationId == j.LocationId &&
                        newer.Category == j.Category && (newer.RequestedUtc > j.RequestedUtc || newer.Status == "Running")))
                .OrderByDescending(j => j.Location.SearchCount).ThenBy(j => j.DueUtc).ThenBy(j => j.Id)
                .FirstOrDefaultAsync(ct);
            if (job == null) return;

            if (job.Status != "Queued")
            {
                job = AreaValuationService.NewJob(job.Location, job.Category, now, options.MaxRadius,
                    retry: IsRetryable(job.Failure) && job.Retry < MaxRetries ? job.Retry + 1 : 0);
                db.AreaMarketResearch.Add(job);
            }

            sources = await Sources(db, job, ct);
            if (sources.Length < 2)
            {
                Fail(job, now, "AuthorizedSourcesMissing", retry: false);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return;
            }

            job.Status = "Running";
            job.StartedUtc = now;
            job.ReservedCalls = CallReservation;
            job.LeaseExpiresUtc = now.AddMinutes(5);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        var location = job.Location;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(115));
        GroundedResearchOutcome? outcome = null;
        string? failure = null;
        try
        {
            outcome = await provider.AnalyzeAsync(new(job.Id, location.Latitude, location.Longitude,
                location.Locality, location.District, location.Taluk, job.Category, null, "", job.RadiusMeters,
                "", $"State: {location.State}. Research date UTC: {now:yyyy-MM-dd}.", sources), deadline.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { failure = "Timeout"; }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            failure = "ProviderError";
            log.LogWarning("Area research {ResearchId} failed ({ErrorType}).", job.Id, e.GetType().Name);
        }

        await using var finish = await AreaValuationService.Lock(db, ct);
        await db.Entry(job).ReloadAsync(ct);
        if (job.Status != "Running") return;
        now = DateTime.UtcNow;
        if (job.LeaseExpiresUtc <= now)
        {
            Fail(job, now, "Interrupted", retry: true);
        }
        else if (!options.StorageAuthorized)
        {
            Fail(job, now, "StorageAuthorizationWithdrawn", retry: false);
        }
        else if (outcome != null)
        {
            job.ProviderCalls = Math.Clamp(outcome.Research.AttemptedCalls + outcome.Review.AttemptedCalls, 0, CallReservation);
            job.Tokens = Math.Max(0, outcome.Research.TotalTokens + outcome.Review.TotalTokens);
            job.Model = outcome.Research.ModelName;
            job.ModelVersion = outcome.Research.ModelVersion;
            job.PromptVersion = outcome.Research.PromptVersion;
            // Reload source registrations in case authorization was withdrawn while the provider was working.
            var evidence = AreaValuationEvidence.Extract(job, outcome, await Sources(db, job, ct), now, options.SourceDays);
            if (evidence.Length == 0)
            {
                var reason = outcome.Research.Status switch
                {
                    "Timeout" or "ProviderError" or "InvalidProviderResponse" => outcome.Research.Status,
                    _ => "InsufficientValidatedEvidence"
                };
                Fail(job, now, reason, retry: reason is "Timeout" or "ProviderError");
            }
            else
            {
                job.Status = "Available";
                job.CompletedUtc = now;
                job.ResearchedUtc = now;
                job.ExpiresUtc = new[] { now.AddDays(options.CacheDays),
                    evidence.Min(e => e.ObservationDateUtc).Date.AddDays(options.SourceDays + 1) }.Min();
                job.DueUtc = job.ExpiresUtc.Value;
                job.MethodologyVersion = AreaValuationEvidence.Methodology;
                job.EvidenceJson = JsonSerializer.Serialize(evidence);
                job.CentralPerCent = AreaValuationEvidence.Median(evidence);
                job.LowPerCent = evidence.Min(e => e.PerCent);
                job.HighPerCent = evidence.Max(e => e.PerCent);
            }
        }
        else Fail(job, now, failure ?? "ProviderError", retry: true);

        await db.SaveChangesAsync(ct);
        await finish.CommitAsync(ct);
    }

    private static bool IsRetryable(string? reason) => reason is "Timeout" or "ProviderError" or "Interrupted";

    private void Fail(AreaMarketResearch job, DateTime now, string reason, bool retry)
    {
        job.Status = "Failed";
        job.Failure = reason;
        job.CompletedUtc = now;
        job.DueUtc = retry && job.Retry < MaxRetries
            ? now.AddMinutes(options.CooldownMinutes * (1 << job.Retry))
            : now.AddMinutes(retry ? options.CacheDays * 1440 : options.CooldownMinutes);
    }

    internal static async Task<AuthorizedMarketSourceInput[]> Sources(LandPriceDbContext db,
        AreaMarketResearch job, CancellationToken ct, bool requestOnly = false)
    {
        var location = job.Location;
        var centre = new Point(location.Longitude, location.Latitude) { SRID = 4326 };
        var registrations = await db.PriceResearch.AsNoTracking()
            .Where(r => r.LandUsage == job.Category && r.Locality.ToLower() == location.Locality &&
                r.Taluk.ToLower() == location.Taluk && r.District.ToLower() == location.District &&
                r.Status != "Rejected" && r.Status != "Withdrawn" && r.Status != "NeedsCorrection" &&
                r.AuthorizedSourcesJson != "[]" && EF.Functions.IsWithinDistance(
                    EF.Property<Point>(r, "Location"), centre, job.RadiusMeters, true))
            .OrderByDescending(r => r.CreatedAtUtc).Take(20).ToListAsync(ct);
        var pin = new GeoCoordinate(location.Latitude, location.Longitude);
        var permitted = registrations.Where(r => pin.DistanceToMeters(new(r.Latitude, r.Longitude)) <= r.CoverageRadiusMeters)
            .SelectMany(r => ReadSources(r.AuthorizedSourcesJson))
            .Where(s => s != null && (requestOnly ? s.LiveProcessingAuthorized : s.RetrievalAndStorageAuthorized) && s.PublicDisplayAuthorized &&
                s.RightsReference?.Trim().Length >= 20 && SafeMarketEvidenceRetriever.IsPublicUrl(s.Url) &&
                Uri.TryCreate(s.Url, UriKind.Absolute, out var url) && url.Query == "" && url.Fragment == "")
            .Where(s => Guid.TryParse(s.RegisteredBy, out _)).ToArray();
        var actors = permitted.Select(s => Guid.Parse(s.RegisteredBy!)).Distinct().ToArray();
        var admins = await db.Users.Where(u => actors.Contains(u.Id) && u.AccountStatus == AccountStatus.Active &&
            u.Role == UserRole.Administrator).Select(u => u.Id).ToListAsync(ct);
        return permitted.Where(s => admins.Contains(Guid.Parse(s.RegisteredBy!)))
            .DistinctBy(s => MarketEvidenceValidator.CanonicalUrl(s.Url)).Take(8).ToArray();
    }

    private static AuthorizedMarketSourceInput[] ReadSources(string json)
    {
        try { return JsonSerializer.Deserialize<AuthorizedMarketSourceInput[]>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }
}
