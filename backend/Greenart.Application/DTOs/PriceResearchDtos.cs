using Greenart.Domain.Enums;
namespace Greenart.Application.DTOs;

public record CreatePriceResearchRequest(string Locality, string District, double Latitude, double Longitude,
    LandUsageType LandUsage, int CoverageRadiusMeters, string RoadAccess, string? Context, string? Taluk = null, decimal? Area = null, string? AreaUnit = null);
public record ResearchVersionRequest(Guid Version);
public record BrokerPriceReviewRequest(Guid Version, string BrokerName, string Evidence, int ObservationCount,
    decimal LowPerCent, decimal HighPerCent, DateTime ObservedAtUtc);
public record PriceApprovalRequest(Guid Version, string Action, decimal LowPerCent, decimal HighPerCent,
    DateTime ValidUntilUtc, string Notes);
public record ModelPriceProposal(string Provider, string Model, string Status, decimal? LowPerCent,
    decimal? HighPerCent, string Reasoning, string[] Sources, DateTime GeneratedAtUtc);
public record ResearchProviderStatus(string Provider, bool Configured);
public record BrokerPriceRangeDto(Guid ResearchId, string Locality, string District, string LandUsage,
    string RoadAccess, int CoverageRadiusMeters, decimal LowPerCent, decimal HighPerCent,
    decimal LowPerSqFt, decimal HighPerSqFt, int ObservationCount, DateTime ReviewedAtUtc,
    DateTime ValidUntilUtc, string Label = "Broker-reviewed market estimate",
    string Notice = "Indicative range checked with a local broker and approved for publication. Not a registered-sale valuation or a guaranteed transaction price.");

public record AskingObservationDto(string SourceName, string SourceUrl, decimal OriginalPrice,
    decimal Area, string AreaUnit, decimal RatePerCent, string Locality, int LandCategory,
    DateTime ObservationDate, double? Latitude, double? Longitude, double? DistanceMeters,
    string EvidenceCategory, string VerificationStatus);

public record MarketPriceRangeDto(Guid ResearchId, string Locality, string District, string LandUsage,
    string RoadAccess, int CoverageRadiusMeters, decimal LowPerCent, decimal HighPerCent,
    decimal LowPerSqFt, decimal HighPerSqFt, string Basis, int ObservationCount,
    DateTime? ReviewedAtUtc, DateTime? GeneratedAtUtc, DateTime ValidUntilUtc,
    string[] Providers, string Label, string Notice, int SourceCount = 0, string? EvidenceUrl = null,
    string ReviewStatus = "NotReviewed", string GroundingStatus = "Unavailable", decimal? TypicalPerCent = null, AskingObservationDto[]? Observations = null);

public record MobilePriceResearchRequest(Guid RequestId, string Locality, string District, double Latitude,
    double Longitude, LandUsageType LandUsage, string RoadAccess, decimal? Area = null, string? AreaUnit = null, string? Taluk = null, bool LiveValuation = false);

public record LiveMarketPriceDto(decimal PerCent, decimal PerSqFt, decimal PerAcre,
    decimal? LowPerCent, decimal? HighPerCent, string Basis, DateTime LatestObservationDate, DateTime ResearchedAtUtc, string? ComparableLandCategory = null);

public record LiveMarketValuationResponse(string Status, CoordinatesDto TargetCoordinates, string Locality,
    string District, LiveMarketPriceDto? Price, string? Message = null, string? UnavailableReason = null);
