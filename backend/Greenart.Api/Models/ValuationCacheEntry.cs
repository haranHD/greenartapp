namespace Greenart.Api.Models;

public sealed class ValuationCacheEntry
{
    public string LocationKey { get; set; } = "";
    public Guid? ValuationId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string? ResearchProvider { get; set; }
    public string? Model { get; set; }
    public string? MethodologyVersion { get; set; }
    public DateTimeOffset? CreatedUtc { get; set; }
    public DateTimeOffset? ExpiresUtc { get; set; }
    public ValuationSnapshot? Snapshot { get; set; }
    public DateTimeOffset? NextRefreshUtc { get; set; }
    public long CacheHits { get; set; }
    public DateTimeOffset? RetryAfterUtc { get; set; }
}
