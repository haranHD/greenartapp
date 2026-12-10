using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Greenart.Api.Configuration;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Greenart.Api.Services.Valuation;

internal sealed class PersistentValuationService(
    GreenartDbContext? db,
    ValuationCachePolicy policy,
    ValuationService generator,
    TimeProvider time,
    IHostApplicationLifetime lifetime,
    ILogger<PersistentValuationService> logger,
    ValuationRefreshOptions? refresh = null,
    MonthlyValuationBudget? budget = null) : IValuationService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    public Task<ValuationExecutionOutcome> EstimateAreaMarketAsync(
        AreaMarketEstimateRequest request, CancellationToken cancellationToken) =>
        RunAsync(request, null, cancellationToken);

    internal Task<ValuationExecutionOutcome> RefreshDueAsync(ValuationCacheEntry candidate, CancellationToken token) =>
        RunAsync(new AreaMarketEstimateRequest
        {
            Latitude = candidate.Latitude,
            Longitude = candidate.Longitude,
            IncludeIndustrial = candidate.LocationKey.EndsWith(":True", StringComparison.Ordinal)
        }, candidate, token);

    private async Task<ValuationExecutionOutcome> RunAsync(AreaMarketEstimateRequest request,
        ValuationCacheEntry? scheduled, CancellationToken cancellationToken)
    {
        if (db is null)
            return CacheUnavailable();

        var key = policy.Key(request);
        try
        {
            var now = time.GetUtcNow();
            if (scheduled is null)
            {
                var candidate = await db.ValuationCache.AsNoTracking().Include(row => row.Snapshot)
                    .SingleOrDefaultAsync(row => row.LocationKey == key, cancellationToken);
                if (Read(candidate, request, now) is { } hit)
                {
                    await RecordHitAsync(key, cancellationToken);
                    return hit;
                }
                if (candidate?.RetryAfterUtc > now)
                    return OlderForClient(Read(candidate, request, now, allowOlder: true), request) ?? RetryLater();
            }
            else if (scheduled.LocationKey != key || budget is null)
            {
                return RetryLater();
            }

            await using var transaction = await db.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.ReadCommitted, cancellationToken);
            // Transaction ownership releases the lock on commit, rollback or loss of the connection.
            var lockId = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            var commandTimeout = db.Database.GetCommandTimeout();
            try
            {
                db.Database.SetCommandTimeout(180);
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock({lockId})", cancellationToken);
            }
            finally
            {
                db.Database.SetCommandTimeout(commandTimeout);
            }
            var entry = await db.ValuationCache.Include(row => row.Snapshot)
                .SingleOrDefaultAsync(row => row.LocationKey == key, cancellationToken);
            now = time.GetUtcNow();
            ValuationResearchAttempt attempt;
            if (scheduled is not null)
            {
                if (entry?.ValuationId != scheduled.ValuationId ||
                    entry?.NextRefreshUtc is not { } due || due > now || entry.RetryAfterUtc > now ||
                    await budget!.ReserveAsync(db.Database.GetConnectionString()!, key, due, now,
                        cancellationToken) is not { } jobId)
                    return RetryLater();
                attempt = await db.ValuationResearchAttempts.SingleAsync(job => job.Id == jobId,
                    lifetime.ApplicationStopping);
            }
            else
            {
                if (Read(entry, request, now) is { } refreshed)
                {
                    await RecordHitAsync(key, cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return refreshed;
                }
                if (entry?.RetryAfterUtc > now)
                    return OlderForClient(Read(entry, request, now, allowOlder: true), request) ?? RetryLater();
                attempt = new ValuationResearchAttempt { Id = Guid.NewGuid(), LocationKey = key, StartedUtc = now };
                db.ValuationResearchAttempts.Add(attempt);
            }

            // After acquiring the lock the work belongs to all waiting callers. An HTTP disconnect
            // can cancel waiting, but does not discard an already dispatched provider request.
            using var work = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
            work.CancelAfter(TimeSpan.FromSeconds(175));
            ValuationExecutionOutcome outcome;
            try
            {
                outcome = await generator.GenerateValuationAsync(request, work.Token);
            }
            catch (OperationCanceledException) when (!lifetime.ApplicationStopping.IsCancellationRequested && work.IsCancellationRequested)
            {
                outcome = new(false, StatusCodes.Status504GatewayTimeout, null, "Timeout",
                    "Land market research is temporarily unavailable.");
            }

            var usage = outcome.Usage;
            now = time.GetUtcNow();
            var older = Read(entry, request, now, allowOlder: true);
            var response = outcome.Response;
            var canStore = outcome.IsSuccess && outcome.CanShareLocation && response is { IsSynthetic: false } &&
                response.Categories.Any(IsQuoted);

            if (entry is null)
            {
                entry = new ValuationCacheEntry
                {
                    LocationKey = key,
                    Latitude = request.Latitude,
                    Longitude = request.Longitude
                };
                db.ValuationCache.Add(entry);
            }

            if (canStore && response is not null)
            {
                var snapshot = CreateSnapshot(response);
                entry.ValuationId = Guid.NewGuid();
                entry.Latitude = request.Latitude;
                entry.Longitude = request.Longitude;
                entry.ResearchProvider = policy.ResearchProvider;
                entry.Model = outcome.Model ?? policy.Model;
                entry.MethodologyVersion = ValuationCachePolicy.MethodologyVersion;
                entry.CreatedUtc = now;
                entry.ExpiresUtc = now.AddHours(policy.TtlHours);
                entry.NextRefreshUtc = now.AddDays(refresh?.IntervalDays ?? 30);
                var history = new ValuationSnapshot
                {
                    ValuationId = entry.ValuationId.Value,
                    LocationKey = key,
                    Latitude = entry.Latitude,
                    Longitude = entry.Longitude,
                    ResearchProvider = entry.ResearchProvider,
                    Model = entry.Model,
                    MethodologyVersion = entry.MethodologyVersion,
                    CreatedUtc = now,
                    ExpiresUtc = entry.ExpiresUtc.Value,
                    NextRefreshUtc = entry.NextRefreshUtc.Value,
                    ResponseJson = JsonSerializer.Serialize(snapshot, Json),
                    ProvenanceJson = policy.ProvenanceJson
                };
                db.ValuationSnapshots.Add(history);
                entry.Snapshot = history;
                entry.RetryAfterUtc = null;
                outcome = Read(entry, request, now)!;
            }
            else
            {
                // Share a short retry window without storing failed responses or replacing older prices.
                entry.RetryAfterUtc = now.Add(RetryDelay);
                outcome = OlderForClient(older, request) ?? outcome;
            }

            attempt.FinishedUtc = now;
            attempt.Status = canStore ? "Succeeded" : "Failed";
            attempt.AiCalls = string.IsNullOrWhiteSpace(usage?.Provider) ? 0 : 1;
            attempt.InputTokens = usage?.InputTokens;
            attempt.OutputTokens = usage?.OutputTokens;
            attempt.TavilyCalls = (usage?.Research?.Searches ?? 0) + (usage?.Research?.ExtractionAttempts > 0 ? 1 : 0);
            attempt.EstimatedCostUsd = usage?.EstimatedCostUsd is { } estimated
                ? estimated + (usage.Research?.EstimatedCostUsd ?? 0) : usage?.Research?.EstimatedCostUsd;
            await db.SaveChangesAsync(lifetime.ApplicationStopping);
            await transaction.CommitAsync(lifetime.ApplicationStopping);
            return outcome;
        }
        catch (Exception ex) when (ex is NpgsqlException or DbUpdateException or TimeoutException or JsonException)
        {
            logger.LogWarning("Valuation cache unavailable ({FailureType}).", ex.GetType().Name);
            return CacheUnavailable();
        }
    }

    private Task<int> RecordHitAsync(string key, CancellationToken token) =>
        db!.ValuationCache.Where(row => row.LocationKey == key)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.CacheHits, row => row.CacheHits + 1), token);

    private ValuationExecutionOutcome? Read(ValuationCacheEntry? entry, AreaMarketEstimateRequest request,
        DateTimeOffset now, bool allowOlder = false)
    {
        if (entry?.Snapshot?.ResponseJson is not { } payload || entry.CreatedUtc is not { } created ||
            entry.ExpiresUtc is not { } expiry)
            return null;

        var effectiveExpiry = created.AddHours(policy.TtlHours);
        if (expiry < effectiveExpiry)
            effectiveExpiry = expiry;
        var isOlder = now >= effectiveExpiry;
        if (isOlder && (!allowOlder || now >= created.AddHours(policy.MaxAgeHours)))
            return null;

        var response = JsonSerializer.Deserialize<AreaMarketEstimateResponse>(payload, Json);
        if (response is null || !response.Categories.Any(IsQuoted) ||
            (isOlder && !response.Categories.Any(HasEvidence)))
            return null;

        response.CacheStatus = isOlder ? "OlderResearch" : "Saved";
        // The stored pin anchors the research. Echo the equivalent input pin for existing API clients.
        response.SelectedLocation.Latitude = request.Latitude;
        response.SelectedLocation.Longitude = request.Longitude;
        foreach (var category in response.Categories)
        {
            category.Origin = "Cache";
            category.ExpiresUtc = effectiveExpiry.ToString("O", CultureInfo.InvariantCulture);
        }
        return new(true, StatusCodes.Status200OK, response, null, null) { SnapshotId = entry.ValuationId };
    }

    private static ValuationExecutionOutcome? OlderForClient(
        ValuationExecutionOutcome? older, AreaMarketEstimateRequest request) =>
        request.AcceptOlderResearch ? older : null;

    private static bool IsQuoted(AreaCategoryResultDto category) =>
        category is { Status: "Available", Central.PerCent: > 0 };

    private static bool HasEvidence(AreaCategoryResultDto category) =>
        IsQuoted(category) && category.UsableComparablesCount > 0;

    private AreaMarketEstimateResponse CreateSnapshot(AreaMarketEstimateResponse response) => new()
    {
        SelectedLocation = new SelectedLocationDto
        {
            Latitude = response.SelectedLocation.Latitude,
            Longitude = response.SelectedLocation.Longitude
        },
        Locality = response.Locality,
        Taluk = response.Taluk,
        District = response.District,
        State = response.State,
        ResearchDate = response.ResearchDate,
        Currency = response.Currency,
        PriceBasis = response.PriceBasis,
        Categories = response.Categories.Select(category => new AreaCategoryResultDto
        {
            Category = category.Category,
            Status = category.Status,
            Central = category.Central,
            Low = category.Low,
            High = category.High,
            SourceCategory = category.SourceCategory,
            Provider = category.Provider,
            Sources = policy.SnapshotAttribution(category.Sources),
            ResearchedUtc = category.ResearchedUtc,
            LastUpdatedUtc = category.LastUpdatedUtc,
            Coverage = category.Coverage,
            Reliability = category.Reliability,
            Origin = category.Origin,
            ExtentValues = category.ExtentValues,
            TotalCandidateCount = category.TotalCandidateCount,
            RejectedComparablesCount = category.RejectedComparablesCount,
            EstimateComparablesCount = category.EstimateComparablesCount,
            UsableComparablesCount = category.UsableComparablesCount,
            LocalityScope = category.LocalityScope,
            EvidenceType = category.EvidenceType,
            ConfidenceLimitation = category.ConfidenceLimitation,
            Limitation = category.EvidenceType == "ClaudeIndicativeEstimate"
                ? "Claude estimated this range from the local or regional market context."
                : category.Status == "Available" ? category.ConfidenceLimitation
                : "The saved research did not establish a reliable rate for this category."
        }).ToList()
    };

    private static ValuationExecutionOutcome CacheUnavailable() =>
        new(false, StatusCodes.Status503ServiceUnavailable, null, "ValuationCacheUnavailable",
            "Saved land market prices are temporarily unavailable.");

    private static ValuationExecutionOutcome RetryLater() =>
        new(false, StatusCodes.Status503ServiceUnavailable, null, "ValuationRetryPending",
            "Land market research recently completed without a reusable result. Try again shortly.");
}

internal sealed class ValuationCachePolicy(AiOptions ai, LandResearchOptions research)
{
    internal const string MethodologyVersion = "area-market-v1";

    private readonly string _namespace = BuildNamespace(ai, research);

    internal string Prefix => $"{MethodologyVersion}:{_namespace}:";
    internal string ResearchProvider => research.Provider;
    internal string ProvenanceJson => JsonSerializer.Serialize(
        research.SourcePermissions.Where(rule => research.UsesTavily && rule.AllowDerivedValuationStorage &&
                (research.Tavily.ApprovedSourceHosts.Contains(rule.Host, StringComparer.OrdinalIgnoreCase) ||
                 research.Tavily.ContextSourceHosts.Contains(rule.Host, StringComparer.OrdinalIgnoreCase)))
            .Select(rule => new { host = rule.Host, scope = rule.ScopedPath, attribution = rule.Attribution,
                retention = rule.Retention, verifiedOn = rule.VerifiedOn,
                terms = Uri.TryCreate(rule.TermsUrl, UriKind.Absolute, out var terms) ? terms.GetLeftPart(UriPartial.Path) : null }));

    internal List<AreaSourceDto>? SnapshotAttribution(List<AreaSourceDto>? sources)
    {
        if (!research.UsesTavily || sources is null)
            return null;

        var registry = new Greenart.Api.Services.Research.LandSourceRegistry(research);
        return sources.Select(source => registry.StorageAttribution(source.Url)).OfType<LandSourcePermission>()
            .DistinctBy(rule => (rule.Host, rule.ScopedPath))
            .Select(rule => new AreaSourceDto
            {
                Source = rule.Attribution,
                Url = new Uri(rule.TermsUrl).GetLeftPart(UriPartial.Path)
            }).ToList();
    }
    internal string Model => ai.GetSelectedProvider() == SelectedAiProvider.OpenAI ? ai.OpenAI.Model : ai.Anthropic.Model;
    internal int TtlHours => ai.ValuationCacheTtlHours;
    internal int MaxAgeHours => Math.Max(TtlHours, ai.ValuationCacheMaxAgeHours);

    internal string Key(AreaMarketEstimateRequest request)
    {
        var industrial = research.UsesTavily || request.IncludeIndustrial ||
            string.Equals(request.Category, LandCategories.Industrial, StringComparison.OrdinalIgnoreCase);
        // Integer cells also normalize negative zero. Research keeps the original pin.
        var lat = (int)Math.Round(request.Latitude * 10_000, MidpointRounding.AwayFromZero);
        var lng = (int)Math.Round(request.Longitude * 10_000, MidpointRounding.AwayFromZero);
        return FormattableString.Invariant($"{Prefix}{lat}:{lng}:{industrial}");
    }

    private static string BuildNamespace(AiOptions ai, LandResearchOptions research)
    {
        var configuration = JsonSerializer.Serialize(new
        {
            Provider = ai.GetSelectedProvider(),
            Model = ai.GetSelectedProvider() == SelectedAiProvider.OpenAI ? ai.OpenAI.Model : ai.Anthropic.Model,
            ai.WebSearchEnabled,
            Research = research.Provider.ToUpperInvariant(),
            research.IncludeNearbyAmenities,
            Permissions = research.UsesTavily ? research.SourcePermissions : [],
            Hosts = research.UsesTavily ? research.Tavily.ApprovedSourceHosts : []
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(configuration)));
    }
}
