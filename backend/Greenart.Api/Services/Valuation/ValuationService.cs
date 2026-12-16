using System.Collections.Concurrent;
using System.Globalization;
using System.Diagnostics;
using System.Text.Json;
using Greenart.Api.Configuration;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Models;
using Greenart.Api.Services.AI;
using Greenart.Api.Services.Location;
using Greenart.Api.Services.Research;

namespace Greenart.Api.Services.Valuation;

public sealed record ValuationExecutionOutcome(
    bool IsSuccess,
    int HttpStatusCode,
    AreaMarketEstimateResponse? Response,
    string? ErrorCode,
    string? ErrorMessage)
{
    public ValuationDiagnosticsDto? Diagnostics { get; init; }
    internal Guid? SnapshotId { get; init; }
    internal bool CanShareLocation { get; init; }
    internal string? Model { get; init; }
    internal AiProviderDiagnostics? Usage { get; init; }
}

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
    AiOptions aiOptions,
    LandResearchOptions researchOptions,
    ILandResearchProvider researchProvider,
    ILogger<ValuationService> logger) : IValuationService
{
    private static readonly HashSet<string> ValidConfidences = new(StringComparer.OrdinalIgnoreCase)
    {
        "Low", "Moderate", "High"
    };

    private static readonly ConcurrentDictionary<string, byte> _inFlightCoordinates = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, (DateTime ExpiresUtc, byte[] Payload)> _inMemoryNativeCache = new(StringComparer.Ordinal);
    private static readonly TimeZoneInfo MarketTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private static readonly TimeSpan NativeCacheTtl = TimeSpan.FromMinutes(30);

    public async Task<ValuationExecutionOutcome> EstimateAreaMarketAsync(
        AreaMarketEstimateRequest request,
        CancellationToken cancellationToken)
    {
        var cacheKey = new ValuationCachePolicy(aiOptions, researchOptions).Key(request);

        if (!request.IncludeDiagnostics && !researchOptions.UsesTavily &&
            _inMemoryNativeCache.TryGetValue(cacheKey, out var cached) &&
            cached.ExpiresUtc > DateTime.UtcNow)
        {
            return new ValuationExecutionOutcome(true, StatusCodes.Status200OK, ReadMemoryResult(cached.Payload, request), null, null);
        }

        if (!_inFlightCoordinates.TryAdd(cacheKey, 0))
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
            var outcome = await GenerateValuationAsync(request, cancellationToken);
            if (!researchOptions.UsesTavily && !request.IncludeDiagnostics &&
                outcome.CanShareLocation && outcome.Response is { } response && response.Categories.Any(category => category.Status == "Available"))
            {
                if (_inMemoryNativeCache.Count >= 200)
                    _inMemoryNativeCache.Clear();
                _inMemoryNativeCache[cacheKey] = (DateTime.UtcNow.Add(NativeCacheTtl), WriteMemoryResult(response));
            }
            return outcome;
        }
        finally
        {
            _inFlightCoordinates.TryRemove(cacheKey, out _);
        }
    }

    // Keep caller hints out of shared results. Each response needs its own exact pin.
    internal static byte[] WriteMemoryResult(AreaMarketEstimateResponse response)
    {
        var snapshot = response.CopyForPin(new SelectedLocationDto());
        return JsonSerializer.SerializeToUtf8Bytes(snapshot);
    }

    internal static AreaMarketEstimateResponse ReadMemoryResult(byte[] payload, AreaMarketEstimateRequest request)
    {
        var result = JsonSerializer.Deserialize<AreaMarketEstimateResponse>(payload)!;
        result.SelectedLocation = new() { Latitude = request.Latitude, Longitude = request.Longitude, Location = request.Location };
        return result;
    }

    internal async Task<ValuationExecutionOutcome> GenerateValuationAsync(
        AreaMarketEstimateRequest request, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        // Stay within the existing mobile request timeout of 185 seconds.
        if (researchOptions.UsesTavily)
            deadline.CancelAfter(TimeSpan.FromSeconds(175));
        var workToken = deadline.Token;
        LandResearchResult? research = null;
        try
        {
            var researchError = researchOptions.Validate(aiOptions);
            if (researchError is not null)
            {
                logger.LogWarning("Land research configuration unavailable: {Reason}", researchError);
                return new ValuationExecutionOutcome(false, StatusCodes.Status503ServiceUnavailable, null,
                    "ResearchNotConfigured", "Land market research is temporarily unavailable.");
            }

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
                workToken);

            // Step 3: Collect optional surrounding area context via Google Places
            var areaContext = !researchOptions.UsesTavily || researchOptions.IncludeNearbyAmenities
                ? await areaContextService.CollectAsync(location, workToken)
                : new AreaContextInfo();

            // Step 4: Build dynamic master prompt
            var researchDate = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, MarketTimeZone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (researchOptions.UsesTavily)
            {
                research = await researchProvider.ResearchAsync(location, workToken);
                workToken.ThrowIfCancellationRequested();
                if (research.FailureKind != AiFailureKind.None)
                    return FailedResearch(research.FailureKind, research.Diagnostics, request.IncludeDiagnostics, clock.ElapsedMilliseconds);
            }

            var valuationContext = new ValuationContext
            {
                Location = location,
                AreaContext = areaContext,
                MasterPrompt = research is null ? promptService.BuildPrompt(location, areaContext, researchDate) : "",
                ResearchDate = researchDate,
                ResearchEvidence = research?.Evidence,
                IncludeIndustrial = research is not null || request.IncludeIndustrial ||
                                    string.Equals(request.Category, LandCategories.Industrial, StringComparison.OrdinalIgnoreCase)
            };

            // Step 5-6: Execute ONLY the selected AI provider
            var aiResult = await provider.GenerateValuationAsync(valuationContext, workToken);
            workToken.ThrowIfCancellationRequested();
            aiResult.Diagnostics.TotalElapsedMilliseconds = clock.ElapsedMilliseconds;
            if (research is not null)
            {
                aiResult.ResearchEvidence = research.Evidence;
                aiResult.Citations = [];
                aiResult.Diagnostics.Research = research.Diagnostics;
                // Only corroborated property results and category gaps are relevant in evidence-only mode.
                aiResult.DevelopmentAssessment = new();
                aiResult.LocationAdvantages = [];
                aiResult.MarketConsiderations = null;
                aiResult.NearbyComparisons = aiResult.NearbyComparisons.Take(8).ToList();
            }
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
                    research is not null ? "Land market analysis is temporarily unavailable." :
                        aiResult.ErrorMessage ?? "AI valuation failed.")
                {
                    Diagnostics = request.IncludeDiagnostics ? ToDiagnosticsDto(d) : null,
                    Usage = d
                };
            }

            // Step 7-9: Normalize, validate categories independently, and convert units deterministically
            var response = BuildValidatedResponse(request, location, areaContext, aiResult, researchDate);
            if (response.Diagnostics is not null)
                response.Diagnostics.TotalElapsedMilliseconds = clock.ElapsedMilliseconds;
            if (research is not null)
                logger.LogInformation("Tavily research completed: Searches={Searches}, Extracted={Extracted}, Credits={Credits}, EstimatedCostUsd={Cost}, ElapsedMs={Elapsed}, EvidenceBlocks={Blocks}",
                    research.Diagnostics.Searches, research.Diagnostics.ExtractionSuccesses,
                    research.Diagnostics.SearchCredits + research.Diagnostics.ExtractionCredits,
                    research.Diagnostics.EstimatedCostUsd, research.Diagnostics.ElapsedMilliseconds, research.Diagnostics.EvidenceBlocks);
            logger.LogInformation(
                "Valuation completed via {Provider} (WebSearch={WebSearch}, SearchCount={SearchCount}, CandidateListings={CandidateListings}, ValidatedListings={ValidatedListings}, AvailableCategories={AvailableCategories}, ElapsedMs={ElapsedMs})",
                aiResult.Diagnostics.Provider,
                aiResult.Diagnostics.WebSearchExecuted,
                aiResult.Diagnostics.WebSearchCount,
                response.Categories.Sum(category => category.TotalCandidateCount),
                response.Categories.Sum(category => category.UsableComparablesCount),
                response.Categories.Count(category => category.Status == "Available"),
                aiResult.Diagnostics.ElapsedMilliseconds);

            return new ValuationExecutionOutcome(true, StatusCodes.Status200OK, response, null, null)
            {
                CanShareLocation = location.IsCanonicalForValuationCache,
                Model = aiResult.Diagnostics.Model,
                Usage = aiResult.Diagnostics
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            return FailedResearch(AiFailureKind.Timeout, research?.Diagnostics, request.IncludeDiagnostics, clock.ElapsedMilliseconds);
        }
    }

    private static ValuationExecutionOutcome FailedResearch(
        AiFailureKind failure, LandResearchDiagnostics? research, bool includeDiagnostics, long elapsedMilliseconds)
    {
        var code = failure switch
        {
            AiFailureKind.Timeout => StatusCodes.Status504GatewayTimeout,
            AiFailureKind.RateLimitExceeded => StatusCodes.Status429TooManyRequests,
            AiFailureKind.BillingExhausted => StatusCodes.Status402PaymentRequired,
            _ => StatusCodes.Status502BadGateway
        };
        return new ValuationExecutionOutcome(false, code, null, failure.ToString(),
            "Land market research is temporarily unavailable.")
        {
            Usage = research is null ? null : new AiProviderDiagnostics { Research = research },
            Diagnostics = includeDiagnostics ? ToDiagnosticsDto(new AiProviderDiagnostics
            {
                Provider = "Tavily",
                Research = research,
                CompletionStatus = failure.ToString(),
                TotalElapsedMilliseconds = elapsedMilliseconds
            }) : null
        };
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
        var validatedComparables = new Dictionary<AiNearbyComparison, ValidatedComparable>();
        foreach (var categoryName in LandCategories.All)
        {
            if (string.Equals(categoryName, LandCategories.Industrial, StringComparison.Ordinal) &&
                !request.IncludeIndustrial && aiResult.ResearchEvidence is null &&
                !string.Equals(request.Category, LandCategories.Industrial, StringComparison.OrdinalIgnoreCase))
            {
                categories.Add(ValidateAndConvertCategory(categoryName, null, aiResult.ProviderName, researchDate, nowIso,
                    ComparableEvidenceValidator.ValidateCategoryComparables(categoryName, [], location, [], DateTime.UtcNow),
                    "Industrial land was not requested for this valuation."));
                continue;
            }

            byCategory.TryGetValue(categoryName, out var raw);
            var compValidation = ComparableEvidenceValidator.ValidateCategoryComparables(
                categoryName,
                aiResult.NearbyComparisons,
                location,
                aiResult.Citations,
                DateTime.UtcNow,
                aiResult.ResearchEvidence);
            foreach (var comparable in compValidation.Validated)
                validatedComparables[comparable.Raw] = comparable;

            categories.Add(ValidateAndConvertCategory(
                categoryName,
                raw,
                aiResult.ProviderName,
                researchDate,
                nowIso,
                compValidation, citations: aiResult.Citations, rawComparables: aiResult.NearbyComparisons));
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
            PriceBasis = categories.Any(c => c.EvidenceType == "ClaudeIndicativeEstimate")
                ? "IncludesIndicativeEstimates"
                : categories.Any(c => c.Status == "Available" && c.EvidenceType is ("VerifiedTransaction" or "MixedVerifiedAndAsking"))
                ? categories.Where(c => c.Status == "Available").All(c => c.EvidenceType == "VerifiedTransaction")
                    ? "VerifiedTransactions" : "MixedMarketEvidence"
                : "AdvertisedAskingPrices",
            DevelopmentAssessment = new DevelopmentAssessmentDto
            {
                Status = aiResult.DevelopmentAssessment.Status,
                Summary = aiResult.DevelopmentAssessment.Summary,
                Confidence = NormalizeConfidence(aiResult.DevelopmentAssessment.Confidence),
                GrowthIndicators = aiResult.DevelopmentAssessment.GrowthIndicators,
                Sources = aiResult.DevelopmentAssessment.Sources.Select(ToSourceDto).ToList()
            },
            NearbyComparisons = aiResult.NearbyComparisons
                .Where(n => aiResult.ResearchEvidence is not null
                    ? validatedComparables.ContainsKey(n) : ComparableEvidenceValidator.IsDistrictCompatible(n.District, location.District))
                .Select(n =>
                {
                    validatedComparables.TryGetValue(n, out var validated);
                    var perCent = validated?.PricePerCent ?? ComparableEvidenceValidator.NormalizePricePerCent(
                        n.TotalAskingPriceInr, n.PropertyExtent, n.OriginalExtentUnit);
                    return new NearbyComparisonDto
                    {
                        Title = n.Title,
                        LandCategory = n.LandCategory,
                        Locality = n.Locality,
                        Taluk = n.Taluk,
                        District = n.District,
                        LandType = n.LandType,
                        ApproximateDistance = n.ApproximateDistance,
                        PropertyExtent = n.PropertyExtent,
                        OriginalExtentUnit = n.OriginalExtentUnit,
                        TotalAskingPriceInr = n.TotalAskingPriceInr,
                        QuotedUnitPriceInr = n.QuotedUnitPriceInr,
                        NormalizedPricePerCentInr = perCent,
                        IsValidatedEvidence = validated is not null,
                        LocalityScope = validated?.GeographyRank switch
                        {
                            0 => "LocalitySpecific",
                            1 or 2 or 3 => "NearbyMarket",
                            4 => "BroaderMarket",
                            _ => null
                        },
                        OriginalPriceUnit = n.OriginalPriceUnit,
                        SourceUrl = n.SourceUrl,
                        SourceWebsite = n.SourceWebsite,
                        EvidenceType = n.EvidenceType,
                        AmenitiesOrAccess = n.AmenitiesOrAccess,
                        IsVerifiedCoordinates = n.IsVerifiedCoordinates,
                        ListingDate = n.ListingDate
                    };
                }).ToList(),
            LocationAdvantages = aiResult.LocationAdvantages,
            MarketConsiderations = aiResult.MarketConsiderations is null
                ? null
                : new MarketConsiderationsDto
                {
                    BuyerNegotiation = aiResult.MarketConsiderations.BuyerNegotiation,
                    SellerPricing = aiResult.MarketConsiderations.SellerPricing
                },
            AreaContext = new AreaContextSummaryDto
            {
                Status = areaContext.IsAvailable ? "Available" : "Unavailable",
                SummaryText = areaContext.IsAvailable ? areaContext.PromptSummary : null,
                Highlights = areaContext.Highlights
            },
            Diagnostics = request.IncludeDiagnostics ? ToDiagnosticsDto(aiResult.Diagnostics) : null
        };
    }

    private static ValuationDiagnosticsDto ToDiagnosticsDto(AiProviderDiagnostics diagnostics) => new()
    {
        Provider = diagnostics.Provider,
        Model = diagnostics.Model,
        CompletionStatus = diagnostics.CompletionStatus,
        WebSearchExecuted = diagnostics.WebSearchExecuted,
        WebSearchCount = diagnostics.WebSearchCount,
        WebSearchToolVersion = diagnostics.WebSearchToolVersion,
        WebSearchQueries = diagnostics.WebSearchQueries,
        NativeCitationExcerptCount = diagnostics.NativeCitationExcerptCount,
        RetrievedSearchResultCount = diagnostics.RetrievedSearchResultCount,
        BilledWebSearchCount = diagnostics.BilledWebSearchCount,
        TotalInputTokens = diagnostics.TotalInputTokens,
        ThinkingOutputTokens = diagnostics.ThinkingOutputTokens,
        RequestedMaxOutputTokens = diagnostics.RequestedMaxOutputTokens,
        CacheCreationOneHourInputTokens = diagnostics.CacheCreationOneHourInputTokens,
        CacheCreationInputTokens = diagnostics.CacheCreationInputTokens,
        CacheReadInputTokens = diagnostics.CacheReadInputTokens,
        EstimatedCostUsd = diagnostics.EstimatedCostUsd,
        Research = diagnostics.Research,
        TotalElapsedMilliseconds = diagnostics.TotalElapsedMilliseconds,
        TotalEstimatedCostUsd = diagnostics.Research is null ? diagnostics.EstimatedCostUsd :
            diagnostics.EstimatedCostUsd.HasValue || diagnostics.CompletionStatus == "NoQualifyingEvidence"
                ? diagnostics.Research.EstimatedCostUsd + (diagnostics.EstimatedCostUsd ?? 0)
                : null,
        ElapsedMilliseconds = diagnostics.ElapsedMilliseconds,
        InputTokens = diagnostics.InputTokens,
        OutputTokens = diagnostics.OutputTokens
    };

    private static AreaCategoryResultDto ValidateAndConvertCategory(
        string categoryName,
        AiCategoryEstimate? estimate,
        string providerName,
        string researchDate,
        string nowIso,
        ComparableValidationSummary summary,
        string? unavailableReason = null,
        IReadOnlyList<AiSourceReference>? citations = null,
        IReadOnlyList<AiNearbyComparison>? rawComparables = null)
    {
        var central = summary.ComputedCentralPerCent;
        var low = summary.ComputedLowPerCent;
        var high = summary.ComputedHighPerCent;
        var usesClaudeRange = (low is null || high is null) &&
            string.Equals(providerName, "Claude", StringComparison.OrdinalIgnoreCase) &&
            estimate?.LowPerCent is decimal modelLow && estimate.HighPerCent is decimal modelHigh &&
            modelLow >= 3m && Math.Round(modelHigh, 2) > Math.Round(modelLow, 2) && modelHigh <= decimal.MaxValue / 1000m;
        if (usesClaudeRange)
        {
            low = estimate!.LowPerCent!.Value;
            high = estimate.HighPerCent!.Value;
            central = low + (high - low) / 2m;
        }

        var available = central.HasValue;
        var hasRange = low.HasValue && high.HasValue && low < high;
        var sourceComparables = available && !usesClaudeRange ? summary.EstimateSample : summary.Validated;
        var sources = sourceComparables.Select(c => new AreaSourceDto
        {
            Source = c.Raw.SourceWebsite ?? c.Raw.Title ?? "Listing evidence",
            Url = c.Raw.SourceUrl!,
            ObservationDateUtc = c.IsFresh ? c.Raw.ListingDate : null
        }).DistinctBy(source => source.Url, StringComparer.OrdinalIgnoreCase).ToList();

        if (!available && citations is { Count: > 0 } && rawComparables is not null)
        {
            var knownUrls = sources.Select(source => source.Url).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in rawComparables.Where(c =>
                (ComparableEvidenceValidator.NormalizeCategoryName(c.LandCategory) ??
                    ComparableEvidenceValidator.NormalizeCategoryName(c.LandType)) == categoryName))
            {
                if (raw.SourceUrl is { } url &&
                    ComparableEvidenceValidator.IsUrlVerifiedAgainstCitations(url, citations) && knownUrls.Add(url))
                    sources.Add(new AreaSourceDto { Source = "Research context · " + (raw.SourceWebsite ?? raw.Locality ?? "Listing"), Url = url });
            }
        }

        return new AreaCategoryResultDto
        {
            Category = categoryName,
            Status = available ? "Available" : "Unavailable",
            Central = central is decimal centralValue ? PriceConverter.ConvertFromPerCent(centralValue) : null,
            Low = hasRange ? PriceConverter.ConvertFromPerCent(low!.Value) : null,
            High = hasRange ? PriceConverter.ConvertFromPerCent(high!.Value) : null,
            SourceCategory = usesClaudeRange ? "ClaudeIndicativeEstimate" : available ? summary.PrimaryEvidenceType switch
            {
                "VerifiedTransaction" => "VerifiedTransactions",
                "MixedVerifiedAndAsking" => "MixedMarketEvidence",
                _ => "AdvertisedAskingPrice"
            } : null,
            Provider = providerName,
            ResearchedUtc = nowIso,
            LastUpdatedUtc = available ? nowIso : null,
            Coverage = available ? new AreaCoverageDto
            {
                Policy = usesClaudeRange ? "ClaudeIndicativeRange" : hasRange ? "AreaLevelAskingRates" : "AreaLevelIndicativeRate",
                ResearchDate = researchDate,
                TwoKeyVerified = false
            } : null,
            Sources = sources,
            Reliability = usesClaudeRange ? "Low" : available ? summary.RecommendedConfidence : null,
            Limitation = usesClaudeRange
                ? estimate?.EstimationBasis ?? "Claude estimated this range from the local or regional market context."
                : available ? summary.ConfidenceReason :
                unavailableReason ?? (summary.CandidateCount > 0 ? summary.ConfidenceReason :
                    estimate?.EstimationBasis ?? summary.ConfidenceReason),
            Origin = "Live",
            ExtentValues = available ? PriceConverter.BuildExtentValues(hasRange ? low : null, central, hasRange ? high : null) : null,
            TotalCandidateCount = summary.CandidateCount,
            RejectedComparablesCount = summary.RejectedCount,
            EstimateComparablesCount = usesClaudeRange ? 0 : summary.EstimateSample.Count,
            RejectionReasons = summary.RejectionReasons,
            UsableComparablesCount = summary.Validated.Count,
            LocalityScope = usesClaudeRange ? null : summary.LocalityScope,
            EvidenceType = usesClaudeRange ? "ClaudeIndicativeEstimate" : summary.PrimaryEvidenceType,
            ConfidenceLimitation = summary.ConfidenceReason
        };
    }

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
