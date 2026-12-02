using System.Collections.Concurrent;
using System.Globalization;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Models;
using Greenart.Api.Services.AI;
using Greenart.Api.Services.Location;

namespace Greenart.Api.Services.Valuation;

public sealed record ValuationExecutionOutcome(
    bool IsSuccess,
    int HttpStatusCode,
    AreaMarketEstimateResponse? Response,
    string? ErrorCode,
    string? ErrorMessage);

public interface IValuationService
{
    Task<ValuationExecutionOutcome> EstimateAreaMarketAsync(
        AreaMarketEstimateRequest request,
        CancellationToken cancellationToken);
}

public sealed class ValuationService(
    ILocationService locationService,
    IAreaContextService areaContextService,
    IValuationPromptService promptService,
    IAiProviderSelector providerSelector,
    ILogger<ValuationService> logger) : IValuationService
{
    private static readonly HashSet<string> ValidConfidences = new(StringComparer.OrdinalIgnoreCase)
    {
        "Low", "Moderate", "High"
    };

    private static readonly ConcurrentDictionary<string, byte> _inFlightCoordinates = new(StringComparer.Ordinal);

    public async Task<ValuationExecutionOutcome> EstimateAreaMarketAsync(
        AreaMarketEstimateRequest request,
        CancellationToken cancellationToken)
    {
        var flightKey = $"{Math.Round(request.Latitude, 4).ToString("F4", CultureInfo.InvariantCulture)}:{Math.Round(request.Longitude, 4).ToString("F4", CultureInfo.InvariantCulture)}";
        if (!_inFlightCoordinates.TryAdd(flightKey, 0))
        {
            return new ValuationExecutionOutcome(
                false,
                StatusCodes.Status409Conflict,
                null,
                "DuplicateRequestInFlight",
                "A valuation request for this location is already in progress. Please wait for it to complete.");
        }

        try
        {
            // Check provider configuration BEFORE calling external paid APIs where possible,
            // but resolve location first or check provider early so we don't waste API calls if AI is unconfigured.
            var (provider, failureKind, configError) = providerSelector.SelectConfiguredProvider();
            if (provider is null)
            {
                return new ValuationExecutionOutcome(
                    false,
                    StatusCodes.Status503ServiceUnavailable,
                    null,
                    failureKind.ToString(),
                    configError ?? "AI valuation provider is not configured.");
            }

            // Step 2: Resolve coordinates via Google Reverse Geocoding
            var location = await locationService.ResolveAsync(
                request.Latitude,
                request.Longitude,
                request.Location,
                cancellationToken);

            // Step 3: Collect optional surrounding area context via Google Places
            var areaContext = await areaContextService.CollectAsync(location, cancellationToken);

            // Step 4: Build dynamic master prompt
            var researchDate = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var masterPrompt = promptService.BuildPrompt(location, areaContext, researchDate);

            var valuationContext = new ValuationContext
            {
                Location = location,
                AreaContext = areaContext,
                MasterPrompt = masterPrompt,
                ResearchDate = researchDate,
                IncludeIndustrial = request.IncludeIndustrial ||
                                    string.Equals(request.Category, LandCategories.Industrial, StringComparison.OrdinalIgnoreCase)
            };

            // Step 5-6: Execute ONLY the selected AI provider
            var aiResult = await provider.GenerateValuationAsync(valuationContext, cancellationToken);
            if (!aiResult.IsSuccess)
            {
                var d = aiResult.Diagnostics;
                logger.LogWarning(
                    "Valuation failed via {Provider} (Model={Model}, FailureKind={FailureKind}, HttpStatus={HttpStatus}, RequestId={RequestId}, StopReason={StopReason}, WebSearchCount={WebSearchCount}, InputTokens={InputTokens}, OutputTokens={OutputTokens}, EstimatedCostUsd={EstimatedCostUsd}, ElapsedMs={ElapsedMs})",
                    d.Provider, d.Model ?? "unknown", aiResult.FailureKind, d.UpstreamHttpStatusCode,
                    d.RequestId ?? "none", d.CompletionStatus, d.WebSearchCount,
                    d.InputTokens, d.OutputTokens, d.EstimatedCostUsd, d.ElapsedMilliseconds);

                var statusCode = aiResult.FailureKind switch
                {
                    AiFailureKind.ProviderNotConfigured or AiFailureKind.MissingApiKey => StatusCodes.Status503ServiceUnavailable,
                    AiFailureKind.BillingExhausted => StatusCodes.Status402PaymentRequired,
                    AiFailureKind.AuthenticationFailure => StatusCodes.Status502BadGateway,
                    AiFailureKind.QuotaExhausted or AiFailureKind.RateLimitExceeded => StatusCodes.Status429TooManyRequests,
                    AiFailureKind.ModelUnavailable => StatusCodes.Status502BadGateway,
                    AiFailureKind.UpstreamServerError => StatusCodes.Status502BadGateway,
                    AiFailureKind.Timeout => StatusCodes.Status504GatewayTimeout,
                    _ => StatusCodes.Status502BadGateway
                };

                return new ValuationExecutionOutcome(
                    false,
                    statusCode,
                    null,
                    aiResult.FailureKind.ToString(),
                    aiResult.ErrorMessage ?? "AI valuation failed.");
            }

            // Step 7-9: Normalize, validate categories independently, and convert units deterministically
            var response = BuildValidatedResponse(request, location, areaContext, aiResult, researchDate);
            logger.LogInformation(
                "Valuation completed via {Provider} (WebSearch={WebSearch}, SearchCount={SearchCount}, ElapsedMs={ElapsedMs})",
                aiResult.Diagnostics.Provider,
                aiResult.Diagnostics.WebSearchExecuted,
                aiResult.Diagnostics.WebSearchCount,
                aiResult.Diagnostics.ElapsedMilliseconds);

            return new ValuationExecutionOutcome(true, StatusCodes.Status200OK, response, null, null);
        }
        finally
        {
            _inFlightCoordinates.TryRemove(flightKey, out _);
        }
    }

    internal static AreaMarketEstimateResponse BuildValidatedResponse(
        AreaMarketEstimateRequest request,
        ResolvedLocation location,
        AreaContextInfo areaContext,
        AiValuationResult aiResult,
        string researchDate)
    {
        var nowIso = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        var byCategory = aiResult.Categories
            .Where(c => !string.IsNullOrWhiteSpace(c.LandCategory))
            .GroupBy(c => c.LandCategory.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var categories = new List<AreaCategoryResultDto>(LandCategories.All.Count);
        foreach (var categoryName in LandCategories.All)
        {
            if (string.Equals(categoryName, LandCategories.Industrial, StringComparison.Ordinal) &&
                !request.IncludeIndustrial &&
                !string.Equals(request.Category, LandCategories.Industrial, StringComparison.OrdinalIgnoreCase))
            {
                categories.Add(UnavailableCategory(categoryName, "Industrial land was not requested for this valuation."));
                continue;
            }

            byCategory.TryGetValue(categoryName, out var raw);
            categories.Add(ValidateAndConvertCategory(categoryName, raw, aiResult.ProviderName, researchDate, nowIso));
        }

        return new AreaMarketEstimateResponse
        {
            SelectedLocation = new SelectedLocationDto
            {
                Latitude = request.Latitude,
                Longitude = request.Longitude,
                Location = request.Location
            },
            Locality = location.Locality,
            Taluk = location.Taluk,
            District = location.District,
            State = location.State,
            Categories = categories,
            IsSynthetic = false,
            LandLens = null,
            ResearchDate = researchDate,
            Currency = "INR",
            PriceBasis = "AdvertisedAskingPrices",
            DevelopmentAssessment = new DevelopmentAssessmentDto
            {
                Status = aiResult.DevelopmentAssessment.Status,
                Summary = aiResult.DevelopmentAssessment.Summary,
                Confidence = NormalizeConfidence(aiResult.DevelopmentAssessment.Confidence),
                GrowthIndicators = aiResult.DevelopmentAssessment.GrowthIndicators,
                Sources = aiResult.DevelopmentAssessment.Sources.Select(ToSourceDto).ToList()
            },
            NearbyComparisons = aiResult.NearbyComparisons.Select(n => new NearbyComparisonDto
            {
                Locality = n.Locality,
                LandType = n.LandType,
                ApproximateDistance = n.ApproximateDistance,
                PropertyExtent = n.PropertyExtent,
                TotalAskingPriceInr = n.TotalAskingPriceInr,
                OriginalPriceUnit = n.OriginalPriceUnit,
                SourceUrl = n.SourceUrl,
                ListingDate = n.ListingDate
            }).ToList(),
            LocationAdvantages = aiResult.LocationAdvantages,
            MarketConsiderations = aiResult.MarketConsiderations is null
                ? null
                : new MarketConsiderationsDto
                {
                    AskingPriceSummary = aiResult.MarketConsiderations.AskingPriceSummary,
                    IndicativeMarketValue = aiResult.MarketConsiderations.IndicativeMarketValue,
                    ExpectedSellingPrice = aiResult.MarketConsiderations.ExpectedSellingPrice,
                    BuyerNegotiation = aiResult.MarketConsiderations.BuyerNegotiation,
                    SellerPricing = aiResult.MarketConsiderations.SellerPricing
                },
            AreaContext = new AreaContextSummaryDto
            {
                Status = areaContext.IsAvailable ? "Available" : "Unavailable",
                SummaryText = areaContext.IsAvailable ? areaContext.PromptSummary : null,
                Highlights = areaContext.Highlights
            },
            Diagnostics = request.IncludeDiagnostics
                ? new ValuationDiagnosticsDto
                {
                    Provider = aiResult.Diagnostics.Provider,
                    Model = aiResult.Diagnostics.Model,
                    CompletionStatus = aiResult.Diagnostics.CompletionStatus,
                    WebSearchExecuted = aiResult.Diagnostics.WebSearchExecuted,
                    WebSearchCount = aiResult.Diagnostics.WebSearchCount,
                    ElapsedMilliseconds = aiResult.Diagnostics.ElapsedMilliseconds,
                    InputTokens = aiResult.Diagnostics.InputTokens,
                    OutputTokens = aiResult.Diagnostics.OutputTokens
                }
                : null
        };
    }

    internal static AreaCategoryResultDto ValidateAndConvertCategory(
        string categoryName,
        AiCategoryEstimate? estimate,
        string providerName,
        string researchDate,
        string nowIso)
    {
        if (estimate is null || !string.Equals(estimate.Status, "Available", StringComparison.OrdinalIgnoreCase))
        {
            return UnavailableCategory(
                categoryName,
                estimate?.EstimationBasis ?? "There is insufficient validated asking-price evidence.");
        }

        if (!estimate.LowPerCent.HasValue || !estimate.CentralPerCent.HasValue || !estimate.HighPerCent.HasValue)
        {
            return UnavailableCategory(categoryName, "Incomplete INR price range returned for this category.");
        }

        var low = estimate.LowPerCent.Value;
        var central = estimate.CentralPerCent.Value;
        var high = estimate.HighPerCent.Value;

        if (low <= 0 || central <= 0 || high <= 0)
        {
            return UnavailableCategory(categoryName, "Returned price values must be positive INR amounts.");
        }

        if (low > high || central < low || central > high)
        {
            return UnavailableCategory(categoryName, "Returned price range was inconsistent (low <= central <= high required).");
        }

        var validSources = estimate.Sources
            .Where(s => Uri.TryCreate(s.Url, UriKind.Absolute, out var uri) &&
                        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .Select(ToSourceDto)
            .ToList();

        if (validSources.Count == 0)
        {
            return UnavailableCategory(categoryName, "Available estimates require at least one supporting research source.");
        }

        var reliability = NormalizeConfidence(estimate.Confidence) ?? "Low";
        var lowRate = PriceConverter.ConvertFromPerCent(low);
        var centralRate = PriceConverter.ConvertFromPerCent(central);
        var highRate = PriceConverter.ConvertFromPerCent(high);

        // Mobile validation requires low.perCent < high.perCent when policy is AreaLevelAskingRates
        var coveragePolicy = lowRate.PerCent < highRate.PerCent
            ? "AreaLevelAskingRates"
            : "AreaLevelIndicativeRate";

        return new AreaCategoryResultDto
        {
            Category = categoryName,
            Status = "Available",
            Low = lowRate,
            Central = centralRate,
            High = highRate,
            SourceCategory = "AdvertisedAskingPrice",
            Provider = providerName,
            ResearchedUtc = nowIso,
            LastUpdatedUtc = nowIso,
            ExpiresUtc = null,
            Coverage = new AreaCoverageDto
            {
                Policy = coveragePolicy,
                ResearchDate = researchDate,
                TwoKeyVerified = false
            },
            Sources = validSources,
            Reliability = reliability,
            Limitation = string.IsNullOrWhiteSpace(estimate.EstimationBasis)
                ? "Indicative area-level asking-price range from web research."
                : estimate.EstimationBasis.Trim(),
            Origin = "Live",
            ExtentValues = PriceConverter.BuildExtentValues(low, central, high)
        };
    }

    private static AreaCategoryResultDto UnavailableCategory(string categoryName, string reason) => new()
    {
        Category = categoryName,
        Status = "Unavailable",
        Central = null,
        Low = null,
        High = null,
        SourceCategory = null,
        Provider = null,
        ResearchedUtc = null,
        LastUpdatedUtc = null,
        ExpiresUtc = null,
        Coverage = null,
        Sources = null,
        Reliability = null,
        Limitation = reason,
        Origin = null,
        ExtentValues = null
    };

    private static AreaSourceDto ToSourceDto(AiSourceReference src) => new()
    {
        Source = src.Title,
        Url = src.Url,
        ObservationDateUtc = src.ObservationDate,
        LicenseUrl = null
    };

    private static string? NormalizeConfidence(string? confidence)
    {
        if (string.IsNullOrWhiteSpace(confidence)) return null;
        return ValidConfidences.FirstOrDefault(c => string.Equals(c, confidence.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
