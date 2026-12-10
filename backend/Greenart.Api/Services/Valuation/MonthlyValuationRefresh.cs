using Greenart.Api.Configuration;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Services.Valuation;

internal sealed class MonthlyValuationBudget(ValuationRefreshOptions options)
{
    private static readonly TimeSpan ReservationLease = TimeSpan.FromMinutes(5);

    internal async Task<Guid?> ReserveAsync(string connectionString, string locationKey, DateTimeOffset due,
        DateTimeOffset now, CancellationToken token)
    {
        if (!options.Enabled || options.CostPerJob <= 0 || options.MonthlyBudget < options.CostPerJob)
            return null;

        // Separate transaction makes this reservation durable before any billable dispatch.
        var dbOptions = new DbContextOptionsBuilder<GreenartDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.UseNetTopologySuite()).Options;
        await using var db = new GreenartDbContext(dbOptions);
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        const long budgetLock = 692350572585702120;
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({budgetLock})", token);

        var scheduled = db.ValuationResearchAttempts.Where(job => job.DueUtc != null);
        var (day, month) = BudgetPeriod(now);
        var monthly = scheduled.Where(job => job.StartedUtc >= month);
        var activeSince = now - ReservationLease;
        if (await scheduled.AnyAsync(job => job.LocationKey == locationKey && job.DueUtc == due, token) ||
            await scheduled.CountAsync(job => job.FinishedUtc == null && job.StartedUtc >= activeSince, token) >= options.MaxConcurrency ||
            await monthly.CountAsync(token) >= options.MaxJobsPerMonth ||
            await scheduled.CountAsync(job => job.StartedUtc >= day, token) >= options.MaxJobsPerDay)
            return null;

        var committed = await monthly.SumAsync(job => job.EstimatedCostUsd > job.ReservedCostUsd
            ? job.EstimatedCostUsd!.Value : job.ReservedCostUsd, token);
        if (committed + options.CostPerJob > options.MonthlyBudget)
            return null;

        var reservation = new ValuationResearchAttempt
        {
            Id = Guid.NewGuid(), LocationKey = locationKey, DueUtc = due, StartedUtc = now,
            ReservedCostUsd = options.CostPerJob
        };
        db.ValuationResearchAttempts.Add(reservation);
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return reservation.Id;
    }

    internal static (DateTimeOffset Day, DateTimeOffset Month) BudgetPeriod(DateTimeOffset now)
    {
        var utc = now.UtcDateTime;
        return (new DateTimeOffset(utc.Date), new DateTimeOffset(utc.Year, utc.Month, 1, 0, 0, 0, TimeSpan.Zero));
    }
}

internal sealed class MonthlyValuationWorker(IServiceScopeFactory scopes, TimeProvider time,
    ValuationCachePolicy policy, ILogger<MonthlyValuationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
                var valuation = scope.ServiceProvider.GetRequiredService<PersistentValuationService>();
                var due = await FindDue(db, policy, time.GetUtcNow(), stoppingToken);
                if (due is not null)
                    await valuation.RefreshDueAsync(due, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Scheduled valuation poll failed ({FailureType}).", ex.GetType().Name);
            }
        }
    }

    internal static Task<ValuationCacheEntry?> FindDue(GreenartDbContext db, ValuationCachePolicy policy,
        DateTimeOffset now, CancellationToken token) =>
        db.ValuationCache.AsNoTracking().Where(row => row.ValuationId.HasValue &&
            row.NextRefreshUtc <= now && (row.RetryAfterUtc == null || row.RetryAfterUtc <= now) &&
            row.LocationKey.StartsWith(policy.Prefix) &&
            !db.ValuationResearchAttempts.Any(job => job.LocationKey == row.LocationKey && job.DueUtc == row.NextRefreshUtc))
        .OrderByDescending(row => row.CacheHits).ThenBy(row => row.NextRefreshUtc).ThenBy(row => row.LocationKey)
        .FirstOrDefaultAsync(token);
}
