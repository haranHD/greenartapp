using System.Globalization;

namespace Greenart.Api.Configuration;

public sealed class ValuationRefreshOptions(IConfiguration configuration)
{
    internal bool Enabled => bool.TryParse(configuration["VALUATION_REFRESH_ENABLED"], out var enabled) && enabled;
    internal int IntervalDays => ReadInt("VALUATION_REFRESH_INTERVAL_DAYS", 30, 1, 365);
    internal int MaxJobsPerDay => ReadInt("VALUATION_REFRESH_MAX_JOBS_PER_DAY", 10, 0, 1000);
    internal int MaxJobsPerMonth => ReadInt("VALUATION_REFRESH_MAX_JOBS_PER_MONTH", 300, 0, 30000);
    internal int MaxConcurrency => ReadInt("VALUATION_REFRESH_MAX_CONCURRENCY", 1, 1, 10);
    internal decimal MonthlyBudget => ReadMoney("VALUATION_REFRESH_MONTHLY_BUDGET_USD", 0);
    internal decimal CostPerJob => ReadMoney("VALUATION_REFRESH_ESTIMATED_JOB_USD", 0);

    private int ReadInt(string key, int fallback, int min, int max) =>
        int.TryParse(configuration[key], out var value) && value >= min && value <= max ? value : fallback;

    private decimal ReadMoney(string key, decimal fallback) =>
        decimal.TryParse(configuration[key], NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            && value >= 0 ? value : fallback;
}
