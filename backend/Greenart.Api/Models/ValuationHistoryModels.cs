namespace Greenart.Api.Models;

public sealed class ValuationSnapshot
{
    public Guid ValuationId { get; set; }
    public string LocationKey { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string ResearchProvider { get; set; } = "";
    public string? Model { get; set; }
    public string MethodologyVersion { get; set; } = "";
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public DateTimeOffset NextRefreshUtc { get; set; }
    public string ResponseJson { get; set; } = "";
    public string? ProvenanceJson { get; set; }
}

public sealed class ValuationResearchAttempt
{
    public Guid Id { get; set; }
    public string LocationKey { get; set; } = "";
    public DateTimeOffset? DueUtc { get; set; }
    public DateTimeOffset StartedUtc { get; set; }
    public DateTimeOffset? FinishedUtc { get; set; }
    public string Status { get; set; } = "Reserved";
    public decimal ReservedCostUsd { get; set; }
    public decimal? EstimatedCostUsd { get; set; }
    public int AiCalls { get; set; }
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public int TavilyCalls { get; set; }
}
