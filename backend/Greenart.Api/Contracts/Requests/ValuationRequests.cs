using System.ComponentModel.DataAnnotations;

namespace Greenart.Api.Contracts.Requests;

public sealed class LocationResolveRequest
{
    [Range(-90.0, 90.0, ErrorMessage = "Latitude must be between -90 and 90.")]
    public double Latitude { get; set; }

    [Range(-180.0, 180.0, ErrorMessage = "Longitude must be between -180 and 180.")]
    public double Longitude { get; set; }
}

public sealed class LocationHintDto
{
    public string? Locality { get; set; }
    public string? Taluk { get; set; }
    public string? District { get; set; }
    public string? State { get; set; }
}

public sealed class AreaMarketEstimateRequest
{
    public Guid? IdempotencyKey { get; set; }

    [Range(-90.0, 90.0, ErrorMessage = "Latitude must be between -90 and 90.")]
    public double Latitude { get; set; }

    [Range(-180.0, 180.0, ErrorMessage = "Longitude must be between -180 and 180.")]
    public double Longitude { get; set; }

    public string? Category { get; set; }
    public bool IncludeIndustrial { get; set; }
    public bool IncludeDiagnostics { get; set; }
    public bool Refresh { get; set; }
    public bool AcceptOlderResearch { get; set; }
    public LocationHintDto? Location { get; set; }
}
