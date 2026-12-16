using Greenart.Api.Models;
using Greenart.Api.Contracts.Requests;

namespace Greenart.Api.Contracts.Responses;

public sealed class LocationResolveResponse
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string? FormattedAddress { get; set; }
    public string? Locality { get; set; }
    public string? Taluk { get; set; }
    public string? District { get; set; }
    public string? State { get; set; }
    public string? Country { get; set; }
    public string? PostalCode { get; set; }
    public string ResolutionStatus { get; set; } = "Resolved";
    public string? Limitation { get; set; }
}

public sealed class SelectedLocationDto
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public LocationHintDto? Location { get; set; }
}

public sealed class AreaRateDto
{
    public decimal PerCent { get; set; }
    public decimal PerSqFt { get; set; }
    public decimal PerAcre { get; set; }
}

public sealed class ExtentValueDto
{
    public string Label { get; set; } = string.Empty;
    public decimal ExtentInCents { get; set; }
    public decimal? LowTotalInr { get; set; }
    public decimal? CentralTotalInr { get; set; }
    public decimal? HighTotalInr { get; set; }
}

public sealed class AreaCoverageDto
{
    public string Policy { get; set; } = "AreaLevelAskingRates";
    public string ResearchDate { get; set; } = string.Empty;
    public bool TwoKeyVerified { get; set; } = false;
}

public sealed class AreaSourceDto
{
    public string Source { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string? ObservationDateUtc { get; set; }
    public string? LicenseUrl { get; set; }
}

public sealed class AreaCategoryResultDto
{
    public string Category { get; set; } = string.Empty;
    public string Status { get; set; } = "Unavailable";
    public AreaRateDto? Central { get; set; }
    public AreaRateDto? Low { get; set; }
    public AreaRateDto? High { get; set; }
    public string? SourceCategory { get; set; }
    public string? Provider { get; set; }
    public string? ResearchedUtc { get; set; }
    public string? LastUpdatedUtc { get; set; }
    public string? ExpiresUtc { get; set; }
    public AreaCoverageDto? Coverage { get; set; }
    public List<AreaSourceDto>? Sources { get; set; }
    public string? Reliability { get; set; }
    public string? Limitation { get; set; }
    public string? Origin { get; set; }
    public List<ExtentValueDto>? ExtentValues { get; set; }
    public int? TotalCandidateCount { get; set; }
    public int? RejectedComparablesCount { get; set; }
    public int? EstimateComparablesCount { get; set; }
    public List<string>? RejectionReasons { get; set; }
    public int? UsableComparablesCount { get; set; }
    public string? LocalityScope { get; set; }
    public string? EvidenceType { get; set; }
    public string? ConfidenceLimitation { get; set; }
}

public sealed class DevelopmentAssessmentDto
{
    public string Status { get; set; } = "Unknown";
    public string? Summary { get; set; }
    public string? Confidence { get; set; }
    public List<string> GrowthIndicators { get; set; } = [];
    public List<AreaSourceDto> Sources { get; set; } = [];
}

public sealed class NearbyComparisonDto
{
    public string? Title { get; set; }
    public string? LandCategory { get; set; }
    public string? Locality { get; set; }
    public string? Taluk { get; set; }
    public string? District { get; set; }
    public string? LandType { get; set; }
    public string? ApproximateDistance { get; set; }
    public string? PropertyExtent { get; set; }
    public string? OriginalExtentUnit { get; set; }
    public decimal? TotalAskingPriceInr { get; set; }
    public decimal? QuotedUnitPriceInr { get; set; }
    public bool? IsValidatedEvidence { get; set; }
    public string? LocalityScope { get; set; }
    public decimal? NormalizedPricePerCentInr { get; set; }
    public string? OriginalPriceUnit { get; set; }
    public string? SourceUrl { get; set; }
    public string? SourceWebsite { get; set; }
    public string? EvidenceType { get; set; }
    public string? AmenitiesOrAccess { get; set; }
    public bool? IsVerifiedCoordinates { get; set; }
    public string? ListingDate { get; set; }
}

public sealed class MarketConsiderationsDto
{
    public string? AskingPriceSummary { get; set; }
    public string? IndicativeMarketValue { get; set; }
    public string? ExpectedSellingPrice { get; set; }
    public string? BuyerNegotiation { get; set; }
    public string? SellerPricing { get; set; }
}

public sealed class AreaContextSummaryDto
{
    public string Status { get; set; } = "Unavailable";
    public string? SummaryText { get; set; }
    public List<string> Highlights { get; set; } = [];
}

public sealed class ValuationDiagnosticsDto
{
    public string Provider { get; set; } = string.Empty;
    public string? Model { get; set; }
    public string CompletionStatus { get; set; } = string.Empty;
    public bool WebSearchExecuted { get; set; }
    public int WebSearchCount { get; set; }
    public string? WebSearchToolVersion { get; set; }
    public List<string>? WebSearchQueries { get; set; }
    public int? NativeCitationExcerptCount { get; set; }
    public int? RetrievedSearchResultCount { get; set; }
    public int? BilledWebSearchCount { get; set; }
    public long? TotalInputTokens { get; set; }
    public int? ThinkingOutputTokens { get; set; }
    public int? RequestedMaxOutputTokens { get; set; }
    public int? CacheCreationOneHourInputTokens { get; set; }
    public long ElapsedMilliseconds { get; set; }
    public int? InputTokens { get; set; }
    public int? CacheCreationInputTokens { get; set; }
    public int? CacheReadInputTokens { get; set; }
    public decimal? EstimatedCostUsd { get; set; }
    public LandResearchDiagnostics? Research { get; set; }
    public long? TotalElapsedMilliseconds { get; set; }
    public decimal? TotalEstimatedCostUsd { get; set; }
    public int? OutputTokens { get; set; }
}

public sealed class AreaMarketEstimateResponse
{
    public SelectedLocationDto SelectedLocation { get; set; } = new();

    internal AreaMarketEstimateResponse CopyForPin(SelectedLocationDto pin)
    {
        var copy = (AreaMarketEstimateResponse)MemberwiseClone();
        copy.SelectedLocation = pin;
        return copy;
    }

    public string? Locality { get; set; }
    public string? Taluk { get; set; }
    public string? District { get; set; }
    public string? State { get; set; }
    public List<AreaCategoryResultDto> Categories { get; set; } = [];
    public bool IsSynthetic { get; set; } = false;
    public object? LandLens { get; set; } = null;

    // Extended provider-independent valuation contract fields
    public string ResearchDate { get; set; } = string.Empty;
    public string? CacheStatus { get; set; }
    public string Currency { get; set; } = "INR";
    public string PriceBasis { get; set; } = "AdvertisedAskingPrices";
    public DevelopmentAssessmentDto DevelopmentAssessment { get; set; } = new();
    public List<NearbyComparisonDto> NearbyComparisons { get; set; } = [];
    public List<string> LocationAdvantages { get; set; } = [];
    public MarketConsiderationsDto? MarketConsiderations { get; set; }
    public AreaContextSummaryDto? AreaContext { get; set; }
    public ValuationDiagnosticsDto? Diagnostics { get; set; }
}
