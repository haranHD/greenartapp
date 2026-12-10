namespace Greenart.Api.Models;

public static class LandCategories
{
    public const string Residential = "Residential";
    public const string Commercial = "Commercial";
    public const string AgriculturalDry = "AgriculturalDry";
    public const string AgriculturalWet = "AgriculturalWet";
    public const string Industrial = "Industrial";

    public static readonly IReadOnlyList<string> All =
    [
        Residential,
        Commercial,
        AgriculturalDry,
        AgriculturalWet,
        Industrial
    ];
}

public sealed class ResolvedLocation
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string? FormattedAddress { get; set; }
    public string? Locality { get; set; }
    public string? TownOrMunicipality { get; set; }
    public string? Taluk { get; set; }
    public string? District { get; set; }
    public string? State { get; set; }
    public string? Country { get; set; }
    public string? PostalCode { get; set; }
    public List<string> NearbyLocalities { get; set; } = [];
    public bool IsResolved { get; set; }
    internal bool IsCanonicalForValuationCache { get; set; }
    public string? Limitation { get; set; }
}

public sealed class AreaContextInfo
{
    public bool IsAvailable { get; set; }
    public string PromptSummary { get; set; } = "No optional surrounding-area Google Places context was retrieved. Proceed using the resolved coordinates and live web search.";
    public List<string> Highlights { get; set; } = [];
}

public sealed class ValuationContext
{
    public required ResolvedLocation Location { get; init; }
    public required AreaContextInfo AreaContext { get; init; }
    public required string MasterPrompt { get; init; }
    public required string ResearchDate { get; init; }
    public bool IncludeIndustrial { get; init; }
    public IReadOnlyList<LandResearchEvidence>? ResearchEvidence { get; init; }
}

public enum AiFailureKind
{
    None = 0,
    ProviderNotConfigured = 1,
    MissingApiKey = 2,
    AuthenticationFailure = 3,
    QuotaExhausted = 4,
    WebSearchToolFailure = 5,
    Timeout = 6,
    InvalidOrIncompleteResponse = 7,
    ProviderError = 8,
    BillingExhausted = 9,
    RateLimitExceeded = 10,
    ModelUnavailable = 11,
    UpstreamServerError = 12
}

public sealed class AiSourceReference
{
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string? Portal { get; set; }
    public string? CitedText { get; set; }
    public string? ObservationDate { get; set; }
}

public sealed class AiCategoryEstimate
{
    public string LandCategory { get; set; } = string.Empty;
    public string Status { get; set; } = "Unavailable";
    public decimal? LowPerCent { get; set; }
    public decimal? CentralPerCent { get; set; }
    public decimal? HighPerCent { get; set; }
    public string? Confidence { get; set; }
    public string? EstimationBasis { get; set; }
    public List<AiSourceReference> Sources { get; set; } = [];
}

public sealed class AiDevelopmentAssessment
{
    public string Status { get; set; } = "Unknown";
    public string? Summary { get; set; }
    public string? Confidence { get; set; }
    public List<string> GrowthIndicators { get; set; } = [];
    public List<AiSourceReference> Sources { get; set; } = [];
}

public sealed class AiNearbyComparison
{
    public string? SourceEvidenceId { get; set; }
    public string? ListingId { get; set; }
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
    public string? OriginalPriceUnit { get; set; }
    public string? SourceUrl { get; set; }
    public string? SourceWebsite { get; set; }
    public string? EvidenceType { get; set; }
    public string? AmenitiesOrAccess { get; set; }
    public bool? IsVerifiedCoordinates { get; set; }
    public string? ListingDate { get; set; }
    public string? EvidenceExcerpt { get; set; }
}

public sealed class AiMarketConsiderations
{
    public string? AskingPriceSummary { get; set; }
    public string? IndicativeMarketValue { get; set; }
    public string? ExpectedSellingPrice { get; set; }
    public string? BuyerNegotiation { get; set; }
    public string? SellerPricing { get; set; }
}

public sealed class AiProviderDiagnostics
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
    public int? OutputTokens { get; set; }
    public int? CacheCreationInputTokens { get; set; }
    public int? CacheReadInputTokens { get; set; }
    public string? RequestId { get; set; }
    public decimal? EstimatedCostUsd { get; set; }
    public int? UpstreamHttpStatusCode { get; set; }
    public LandResearchDiagnostics? Research { get; set; }
    public long? TotalElapsedMilliseconds { get; set; }
}

public sealed class AiValuationResult
{
    public bool IsSuccess { get; set; }
    public AiFailureKind FailureKind { get; set; } = AiFailureKind.None;
    public string? ErrorMessage { get; set; }
    public string ProviderName { get; set; } = string.Empty;
    public AiDevelopmentAssessment DevelopmentAssessment { get; set; } = new();
    public List<AiCategoryEstimate> Categories { get; set; } = [];
    public List<AiNearbyComparison> NearbyComparisons { get; set; } = [];
    public List<string> LocationAdvantages { get; set; } = [];
    public AiMarketConsiderations? MarketConsiderations { get; set; }
    public List<AiSourceReference> Citations { get; set; } = [];
    public IReadOnlyList<LandResearchEvidence>? ResearchEvidence { get; set; }
    public AiProviderDiagnostics Diagnostics { get; set; } = new();
}
