namespace Greenart.Api.Pricing;

internal sealed class AreaValuationOptions(IConfiguration config)
{
    public bool LiveResearchAuthorized => config.GetValue<bool>("AreaValuation:AuthorizedLiveResearch");
    public bool TavilyPilotEnabled => config.GetValue<bool>("AreaValuation:TavilyPilotEnabled");
    public bool StorageAuthorized => config.GetValue<bool>("AreaValuation:AuthorizedPersistence");
    public bool RefreshEnabled => config.GetValue<bool>("AreaValuation:RefreshEnabled");
    public int MaxRadius => Read("MaxRadiusMeters", 1000, 50, 5000);
    public int CacheDays => Read("CacheDays", 30, 1, 90);
    public int SourceDays => Read("MaxObservationAgeDays", 90, 1, 365);
    public int CooldownMinutes => Read("CooldownMinutes", 120, 5, 1440);
    public int DailyCalls => Read("DailyResearchCalls", 0, 0, 10000);
    public int MonthlyCalls => Read("MonthlyResearchCalls", 0, 0, 300000);
    private int Read(string key, int fallback, int minimum, int maximum) =>
        Math.Clamp(config.GetValue($"AreaValuation:{key}", fallback), minimum, maximum);
}
