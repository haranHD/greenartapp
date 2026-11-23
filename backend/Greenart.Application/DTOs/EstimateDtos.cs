using Greenart.Application.Estimation;
using Greenart.Domain.Enums;

namespace Greenart.Application.DTOs;

public record CoordinatesDto(double Latitude, double Longitude);

public record CalculateEstimateRequest(
    double Latitude,
    double Longitude,
    LandUsageType LandUsage = LandUsageType.Residential,
    double RadiusMeters = 1000.0,
    AreaUnit PreferredUnit = AreaUnit.Cent,
    decimal? TargetArea = null,
    AreaUnit? TargetAreaUnit = null,
    string? Locality = null,
    string? District = null,
    bool ForceFresh = false,
    string? RoadFrontage = null,
    string? SurroundingAmenities = null
);

public record PriceRangeDto(
    decimal MinRate,
    decimal Percentile25,
    decimal MedianRate,
    decimal Percentile75,
    decimal MaxRate,
    string Unit,
    MarketRateBufferDto? MarketRateBuffer = null
);

public record SourceCategoryBreakdownDto(
    string Category,
    int Count
);

public record GuidelineReferenceDto(
    decimal GuidelineRatePerCent,
    decimal GuidelineRatePerSqFt,
    string Locality,
    string? SurveyNumber,
    string LegalNotice,
    string SectionLabel = "Government Guideline Benchmark"
);

public record AskingPriceReferenceDto(
    int ListingCount,
    decimal MedianRatePerSqFt,
    decimal MedianRatePerCent,
    decimal MinRatePerSqFt,
    decimal MaxRatePerSqFt,
    string Notice,
    string SectionLabel = "Asking Price Benchmark",
    IReadOnlyList<SaleObservationDto>? Observations = null
);

public record SourceCitationDto(
    string Title,
    string Url,
    string Portal
);

public record LiveMarketCompsDto(
    decimal MinPricePerCentLakhs,
    decimal MaxPricePerCentLakhs,
    string PricePerSqFtRange,
    int ComparableListingsCount,
    List<string> KeyLandmarksUsed,
    string SourceSummary,
    List<string> SourcePortals,
    string ResolvedLocality,
    List<SourceCitationDto>? Citations = null,
    string? MicroMarketTier = null,
    decimal? MinPricePerSqFt = null,
    decimal? MaxPricePerSqFt = null,
    decimal? PricePerAcreLakhs = null,
    string? ConfidenceLevel = null,
    string? ValuationRationale = null,
    bool IsLiveSearchGrounded = true
);

public record TotalValuationDto(
    decimal TotalEstimatedPrice,
    decimal TotalPriceMin,
    decimal TotalPriceMax,
    decimal AreaValue,
    string AreaUnit,
    decimal EquivalentSqFt,
    decimal EquivalentCents,
    decimal? TotalGuidelinePrice = null
);

public record SaleObservationDto(
    Guid Id, string SourceReference, DateTime ObservationDate, string EvidenceCategory,
    string VerificationStatus, decimal OriginalPrice, decimal Area, string AreaUnit,
    decimal RatePerCent, string Locality, string LandUsage, CoordinatesDto Coordinates, double DistanceMeters
);

public record EstimateSuccessResponse(
    string Status,
    CoordinatesDto TargetCoordinates,
    double SearchRadiusMeters,
    int ComparableRecordCount,
    string Confidence,
    PriceRangeDto PriceRangePerCent,
    PriceRangeDto PriceRangePerSqFt,
    DateTime EarliestRecordDate,
    DateTime LatestRecordDate,
    List<SourceCategoryBreakdownDto> SourceBreakdown,
    GuidelineReferenceDto? GovernmentGuidelineReference,
    string Disclaimer,
    AskingPriceReferenceDto? AskingPriceReference = null,
    TotalValuationDto? TotalValuation = null,
    string? CalculationExplanation = null,
    ValuationFactorBreakdownDto? FactorBreakdown = null,
    string SectionLabel = "Completed Transaction Evidence",
    string? GuidelineLookupStatus = null,
    string? GuidelineLookupMessage = null,
    LiveMarketCompsDto? LiveMarketComps = null,
    IReadOnlyList<SaleObservationDto>? Observations = null,
    string? EvidenceNotice = null
);

public record CleanLandEstimateResult(
    decimal EstimatedRatePerCent,
    decimal MinRatePerCent,
    decimal MaxRatePerCent,
    decimal RatePerSqFt,
    decimal MinRatePerSqFt,
    decimal MaxRatePerSqFt,
    decimal RatePerAcre,
    string MarketSummary,
    string TierClassification
);

public record EstimateInsufficientDataResponse(
    string Status,
    CoordinatesDto TargetCoordinates,
    double SearchRadiusMeters,
    int ComparableRecordsFound,
    int MinimumRequiredRecords,
    string Message,
    List<string> Recommendations,
    GuidelineReferenceDto? GovernmentGuidelineReference = null,
    AskingPriceReferenceDto? AskingPriceReference = null,
    decimal? TotalGuidelineValuation = null,
    ValuationFactorBreakdownDto? FactorBreakdown = null,
    string SectionLabel = "Completed Transaction Evidence",
    string? GuidelineLookupStatus = null,
    string? GuidelineLookupMessage = null,
    LiveMarketCompsDto? LiveMarketComps = null
);
