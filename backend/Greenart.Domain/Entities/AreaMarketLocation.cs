using Greenart.Domain.Enums;

namespace Greenart.Domain.Entities;

public sealed class AreaMarketLocation
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public string Locality { get; init; } = "";
    public string Taluk { get; init; } = "";
    public string District { get; init; } = "";
    public string State { get; init; } = "";
    public DateTime FirstSearchedUtc { get; init; }
    public DateTime LastSearchedUtc { get; set; }
    public long SearchCount { get; set; }
    public long CategoryHits { get; set; }
    public long CategoryMisses { get; set; }
}

public sealed class AreaMarketResearch
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LocationId { get; init; }
    public AreaMarketLocation Location { get; init; } = null!;
    public LandUsageType Category { get; init; }
    public DateTime RequestedUtc { get; init; }
    public DateTime DueUtc { get; set; }
    public DateTime? StartedUtc { get; set; }
    public DateTime? LeaseExpiresUtc { get; set; }
    public DateTime? CompletedUtc { get; set; }
    public DateTime? ExpiresUtc { get; set; }
    public DateTime? InvalidatedUtc { get; set; }
    public string Status { get; set; } = "Queued";
    public string? Failure { get; set; }
    public string? RequestedBy { get; init; }
    public int Retry { get; init; }
    public int RadiusMeters { get; set; }
    public int ReservedCalls { get; set; }
    public int ProviderCalls { get; set; }
    public int Tokens { get; set; }
    public string Model { get; set; } = "";
    public string ModelVersion { get; set; } = "";
    public string PromptVersion { get; set; } = "";
    public string MethodologyVersion { get; set; } = "";
    public DateTime? ResearchedUtc { get; set; }
    public decimal? CentralPerCent { get; set; }
    public decimal? LowPerCent { get; set; }
    public decimal? HighPerCent { get; set; }
    public string EvidenceJson { get; set; } = "[]";
}
