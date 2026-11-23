using Greenart.Application.Estimation;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Greenart.Infrastructure.Services;

public class GeminiLandIntelligenceService : IGeminiLandIntelligenceService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<GeminiLandIntelligenceService> _logger;
    private readonly string _apiKey;
    private readonly string _model;
    private readonly string _baseUrl;
    private readonly bool _isTesting;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey);

    public GeminiLandIntelligenceService(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<GeminiLandIntelligenceService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        _isTesting = string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Testing", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"), "Testing", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(configuration["ASPNETCORE_ENVIRONMENT"], "Testing", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(configuration["DOTNET_ENVIRONMENT"], "Testing", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(configuration["Environment"], "Testing", StringComparison.OrdinalIgnoreCase);

        _apiKey = ResolveConfigValue(configuration, "GeminiSettings:ApiKey", "GEMINI_API_KEY", "GeminiSettings__ApiKey");

        _model = ResolveConfigValue(configuration, "GeminiSettings:Model", "GEMINI_MODEL", "GeminiSettings__Model");
        if (string.IsNullOrWhiteSpace(_model))
        {
            _model = "gemini-3-flash-preview";
        }

        _baseUrl = ResolveConfigValue(configuration, "GeminiSettings:BaseUrl", "GEMINI_BASE_URL", "GeminiSettings__BaseUrl");
        if (string.IsNullOrWhiteSpace(_baseUrl))
        {
            _baseUrl = "https://generativelanguage.googleapis.com/v1beta";
        }

        var timeoutSeconds = 30;
        if (int.TryParse(configuration["GeminiSettings:TimeoutSeconds"], out var t) && t > 0)
        {
            timeoutSeconds = t;
        }

        _httpClient.Timeout = TimeSpan.FromSeconds(timeoutSeconds);

        if (IsConfigured)
        {
            _logger.LogInformation("GeminiLandIntelligenceService initialized. Configured: True, Model: {Model}, BaseUrl: {BaseUrl}", _model, _baseUrl);
        }
        else
        {
            _logger.LogWarning("GeminiLandIntelligenceService initialized without API key; qualitative commentary is unavailable.");
        }

    }

    private static string ResolveConfigValue(IConfiguration configuration, string sectionKey, params string[] envFallbackKeys)
    {
        var val = configuration[sectionKey];
        if (!string.IsNullOrWhiteSpace(val)) return val.Trim();

        foreach (var key in envFallbackKeys)
        {
            val = configuration[key];
            if (!string.IsNullOrWhiteSpace(val)) return val.Trim();

            val = Environment.GetEnvironmentVariable(key);
            if (!string.IsNullOrWhiteSpace(val)) return val.Trim();
        }

        return string.Empty;
    }

    public async Task<AiLandPriceIntelligenceResponse?> AnalyzeLandPriceAsync(
        AiLandPriceIntelligenceRequest request,
        GuidelineReferenceDto? guidelineBenchmark,
        PriceRangeDto? marketObservedPerCent,
        PriceRangeDto? marketObservedPerSqFt,
        AskingPriceReferenceDto? askingPriceReference,
        CancellationToken ct = default)
    {
        if (!IsConfigured)
        {
            _logger.LogWarning("Gemini API Key is not configured. Skipping AI land intelligence generation.");
            return null;
        }

        var sw = Stopwatch.StartNew();

        var locality = !string.IsNullOrWhiteSpace(request.Locality)
            ? request.Locality
            : guidelineBenchmark?.Locality ?? "Tamil Nadu Locality";

        var district = !string.IsNullOrWhiteSpace(request.District)
            ? request.District
            : "Tamil Nadu";

        var prompt = BuildPrompt(request, locality, district, guidelineBenchmark, marketObservedPerCent, askingPriceReference);

        var requestBody = new
        {
            contents = new[]
            {
                new
                {
                    parts = new[]
                    {
                        new { text = prompt }
                    }
                }
            },
            generationConfig = new
            {
                responseMimeType = "application/json",
                temperature = 0.0,
                seed = 42
            }
        };

        var endpoint = $"{_baseUrl.TrimEnd('/')}/models/{_model}:generateContent";

        try
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(requestBody, options: JsonOpts)
            };
            httpRequest.Headers.Add("x-goog-api-key", _apiKey);

            using var response = await _httpClient.SendAsync(httpRequest, ct);
            sw.Stop();

            _logger.LogInformation("Gemini API call to {Model} completed with HTTP {StatusCode} in {ElapsedMs}ms",
                _model, (int)response.StatusCode, sw.ElapsedMilliseconds);

            if (!response.IsSuccessStatusCode)
            {
                var errContent = await response.Content.ReadAsStringAsync(ct);
                _logger.LogWarning("Gemini API returned error HTTP {StatusCode}: {ErrorContent}",
                    (int)response.StatusCode, errContent);
                return null;
            }

            var root = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOpts, ct);
            if (!root.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            {
                _logger.LogWarning("Gemini API returned no candidates.");
                return null;
            }

            var firstCandidate = candidates[0];
            if (!firstCandidate.TryGetProperty("content", out var content) ||
                !content.TryGetProperty("parts", out var parts) ||
                parts.GetArrayLength() == 0)
            {
                return null;
            }

            var textJson = parts[0].GetProperty("text").GetString();
            if (string.IsNullOrWhiteSpace(textJson)) return null;

            using var parsedDoc = JsonDocument.Parse(textJson);
            var parsed = parsedDoc.RootElement;

            // Price numbers are STRICTLY derived from verified market evidence - Gemini never synthesizes or alters prices
            var estPerCent = marketObservedPerCent?.MedianRate ?? 0m;
            var estPerSqFt = marketObservedPerSqFt?.MedianRate ?? (estPerCent > 0 ? Math.Round(estPerCent / LandArea.SqFtPerCent, 2) : 0m);

            var priceRangeSummary = parsed.TryGetProperty("priceRangeSummary", out var pr)
                ? pr.GetString() ?? string.Empty
                : (estPerCent > 0
                    ? $"Completed Transaction Evidence: Verified market median ₹{estPerCent:N0}/Cent (₹{estPerSqFt:N0}/Sq.Ft)."
                    : "Completed Transaction Evidence: Insufficient verified sales data to establish market price.");

            var marketSentiment = parsed.TryGetProperty("marketSentiment", out var ms)
                ? ms.GetString() ?? "Moderate Growth"
                : "Moderate Growth";

            var growthDrivers = new List<string>();
            if (parsed.TryGetProperty("growthDrivers", out var gd) && gd.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in gd.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String) growthDrivers.Add(item.GetString()!);
                }
            }

            var negotiationTips = new List<string>();
            if (parsed.TryGetProperty("negotiationTips", out var nt) && nt.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in nt.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String) negotiationTips.Add(item.GetString()!);
                }
            }

            var dueDiligence = new List<string>();
            if (parsed.TryGetProperty("dueDiligenceChecklist", out var dd) && dd.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in dd.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String) dueDiligence.Add(item.GetString()!);
                }
            }
            if (dueDiligence.Count == 0)
            {
                dueDiligence.AddRange(new[]
                {
                    "Verify Patta / Chitta in Tamil Nadu e-Services (Anytime / Anywhere Patta Portal)",
                    "Check 30-year Encumbrance Certificate (EC) on TNREGINET for non-mortgage clearance",
                    "Verify DTCP or CMDA layout planning approval and RERA registration for residential plots",
                    "Survey Boundary Check (FMB - Field Measurement Book) with Sub-Registrar / Village Administrative Officer (VAO)"
                });
            }

            // Total Valuation calculation if user provided TargetArea and verified market price exists
            TotalValuationDto? totalValuation = null;
            if (estPerSqFt > 0 && request.TargetArea.HasValue && request.TargetArea.Value > 0)
            {
                var unit = request.TargetAreaUnit ?? Domain.Enums.AreaUnit.Cent;
                var landArea = new LandArea(request.TargetArea.Value, unit);
                var equivSqFt = landArea.ToSqFt();
                var equivCents = landArea.ToCents();

                var totalEst = Math.Round(estPerSqFt * equivSqFt, 2);
                var minSqFt = marketObservedPerSqFt?.MinRate ?? estPerSqFt;
                var maxSqFt = marketObservedPerSqFt?.MaxRate ?? estPerSqFt;
                var totalMin = Math.Round(minSqFt * equivSqFt, 2);
                var totalMax = Math.Round(maxSqFt * equivSqFt, 2);

                decimal? totalGuideline = null;
                if (guidelineBenchmark != null)
                {
                    totalGuideline = Math.Round(guidelineBenchmark.GuidelineRatePerSqFt * equivSqFt, 2);
                }

                totalValuation = new TotalValuationDto(
                    TotalEstimatedPrice: totalEst,
                    TotalPriceMin: totalMin,
                    TotalPriceMax: totalMax,
                    AreaValue: request.TargetArea.Value,
                    AreaUnit: unit.ToString(),
                    EquivalentSqFt: Math.Round(equivSqFt, 2),
                    EquivalentCents: Math.Round(equivCents, 2),
                    TotalGuidelinePrice: totalGuideline
                );
            }

            return new AiLandPriceIntelligenceResponse(
                Status: "Success",
                TargetCoordinates: new CoordinatesDto(request.Latitude, request.Longitude),
                Locality: locality,
                District: district,
                LandUsage: request.LandUsage.ToString(),
                EstimatedCurrentPricePerCent: Math.Round(estPerCent, 2),
                EstimatedCurrentPricePerSqFt: Math.Round(estPerSqFt, 2),
                PriceRangeSummary: priceRangeSummary,
                MarketSentiment: marketSentiment,
                GrowthDrivers: growthDrivers,
                NegotiationTips: negotiationTips,
                DueDiligenceChecklist: dueDiligence,
                GovernmentGuidelineReference: guidelineBenchmark,
                TotalValuation: totalValuation,
                Model: _model,
                GeneratedAtUtc: DateTime.UtcNow,
                FactorBreakdown: null,
                SectionLabel: "Completed Transaction Evidence"
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error occurred while calling Gemini AI Land Intelligence Service.");
            return null;
        }
    }

    private static string BuildPrompt(
        AiLandPriceIntelligenceRequest request,
        string locality,
        string district,
        GuidelineReferenceDto? guideline,
        PriceRangeDto? market,
        AskingPriceReferenceDto? asking)
    {
        var guidelineInfo = guideline != null
            ? $"Government Guideline Benchmark: ₹{guideline.GuidelineRatePerCent:N0}/Cent (₹{guideline.GuidelineRatePerSqFt:N0}/Sq.Ft) statutory benchmark from TNREGINET for stamp duty calculation."
            : "Government Guideline Benchmark: None available in immediate radius.";

        var marketInfo = market != null
            ? $"Completed Transaction Evidence: Verified market rate median ₹{market.MedianRate:N0}/Cent (₹{market.MinRate:N0} - ₹{market.MaxRate:N0}/Cent)."
            : "Completed Transaction Evidence: No verified completed sale records available.";

        var askingInfo = asking != null
            ? $"Asking Price Benchmark: Local advertised asking price median ₹{asking.MedianRatePerCent:N0}/Cent across {asking.ListingCount} listing(s)."
            : "Asking Price Benchmark: No current asking listings recorded.";

        var areaInfo = request.TargetArea.HasValue
            ? $"Target Property Size: {request.TargetArea.Value} {request.TargetAreaUnit ?? Domain.Enums.AreaUnit.Cent}"
            : "Target Property Size: Unknown.";

        var roadFrontage = !string.IsNullOrWhiteSpace(request.RoadFrontage)
            ? request.RoadFrontage
            : "Unknown";

        var amenities = !string.IsNullOrWhiteSpace(request.SurroundingAmenities)
            ? request.SurroundingAmenities
            : "Unknown";

        return $@"You are a Senior Geospatial Property Analyst specializing in Tamil Nadu, India.
Explain the local land market context, micro-location characteristics, growth dynamics, and due diligence checks for the following property based ONLY on the evidence provided:

Target Location: {locality}, {district}, Tamil Nadu, India
Geographic Coordinates: Latitude {request.Latitude:F4}, Longitude {request.Longitude:F4}
Land Classification: {request.LandUsage}
{areaInfo}

Micro-Location Attributes (for qualitative contextual analysis only):
- Road Frontage: {roadFrontage}
- Surrounding Civic & Social Anchors: {amenities}

Strict Reference Evidence:
- {marketInfo}
- {guidelineInfo}
- {askingInfo}

RULES:
1. Base your qualitative explanations STRICTLY on the real evidence provided above.
2. DO NOT invent, calculate, or alter any numeric land prices. All pricing is determined solely by verified registry evidence.
3. Write clear explanations for market sentiment, infrastructure growth drivers, negotiation tips comparing verified transactions vs asking vs guideline, and legal due diligence steps in Tamil Nadu.

Respond strictly in valid JSON format with the following keys:
{{
  ""priceRangeSummary"": ""<concise 2-sentence summary explaining the market context based strictly on the provided evidence>"",
  ""marketSentiment"": ""<qualitative market sentiment, e.g. High Demand | Developing Corridor | Stable / Steady | Agricultural>"",
  ""growthDrivers"": [
    ""<specific regional infrastructure or connectivity driver 1>"",
    ""<specific driver 2>""
  ],
  ""negotiationTips"": [
    ""<practical negotiation tip 1 for buyers dealing with local sellers based on the evidence>"",
    ""<practical negotiation tip 2>""
  ],
  ""dueDiligenceChecklist"": [
    ""<essential legal check 1 in Tamil Nadu, e.g. Patta verification on e-Services, 30-year EC on TNREGINET, DTCP/RERA approval, FMB survey>"",
    ""<essential legal check 2>""
  ]
}}";
    }

    public async Task<CleanLandEstimateResult?> EstimatePriceAsync(
        double latitude,
        double longitude,
        string locality,
        string district,
        LandUsageType landUsage,
        CancellationToken ct = default)
    {
        var resolvedLocality = !string.IsNullOrWhiteSpace(locality) ? locality.Trim() : "Tamil Nadu Locality";
        var resolvedDistrict = TamilNaduGeoBounds.NormalizeDistrict(district, "Coimbatore");

        // Calculate distance from city center and classify micro-market tier
        var (distanceKm, tierName) = ClassifyMicroMarketTier(latitude, longitude, resolvedDistrict);

        if (!IsConfigured || _isTesting)
        {
            _logger.LogInformation("Gemini API is not configured or in testing environment; skipping AI land price estimation.");
            return null;
        }

        try
        {
            var prompt = $@"You are an expert Tamil Nadu property valuation analyst.
Estimate the realistic prevailing open-market land price per Cent for the following pinned location in Tamil Nadu:

- Location: {resolvedLocality}, {resolvedDistrict}, Tamil Nadu, India
- Coordinates: Latitude {latitude:F4}, Longitude {longitude:F4}
- Micro-Market Tier: {tierName} (approximately {distanceKm:F1} km from {resolvedDistrict} central hub)
- Land Classification: {landUsage}

Rules:
1. Output realistic market prices in Indian Rupees (INR) per Cent. (1 Cent = 435.6 sq.ft).
2. Differentiate strictly based on location tier: Prime city core rates are significantly higher than outer layouts or rural agricultural outskirts.
3. For Agricultural land, price per cent must reflect agricultural land values, not residential plots.

Respond strictly in valid JSON format:
{{
  ""estimatedRatePerCent"": 1200000,
  ""minRatePerCent"": 1050000,
  ""maxRatePerCent"": 1350000,
  ""marketSummary"": ""Concise 2-sentence market explanation for {resolvedLocality}.""
}}";

            var responseJson = await CallGeminiRawAsync(prompt, ct);
            if (!string.IsNullOrWhiteSpace(responseJson))
            {
                var cleanJson = CleanJsonResponse(responseJson);
                using var doc = JsonDocument.Parse(cleanJson);
                var root = doc.RootElement;

                decimal estRate = 0m;
                decimal minRate = 0m;
                decimal maxRate = 0m;
                string summary = "";

                if (root.TryGetProperty("estimatedRatePerCent", out var er) && er.TryGetDecimal(out var erVal)) estRate = erVal;
                if (root.TryGetProperty("minRatePerCent", out var mr) && mr.TryGetDecimal(out var mrVal)) minRate = mrVal;
                if (root.TryGetProperty("maxRatePerCent", out var xr) && xr.TryGetDecimal(out var xrVal)) maxRate = xrVal;
                if (root.TryGetProperty("marketSummary", out var ms)) summary = ms.GetString() ?? "";

                if (estRate > 0)
                {
                    if (minRate <= 0) minRate = Math.Round(estRate * 0.90m, 2);
                    if (maxRate <= 0 || maxRate < estRate) maxRate = Math.Round(estRate * 1.10m, 2);

                    decimal perSqFt = Math.Round(estRate / 435.6m, 2);
                    decimal minSqFt = Math.Round(minRate / 435.6m, 2);
                    decimal maxSqFt = Math.Round(maxRate / 435.6m, 2);
                    decimal perAcre = Math.Round(estRate * 75m, 2); // 3/4 layout development deduction factor

                    return new CleanLandEstimateResult(
                        EstimatedRatePerCent: estRate,
                        MinRatePerCent: minRate,
                        MaxRatePerCent: maxRate,
                        RatePerSqFt: perSqFt,
                        MinRatePerSqFt: minSqFt,
                        MaxRatePerSqFt: maxSqFt,
                        RatePerAcre: perAcre,
                        MarketSummary: summary,
                        TierClassification: tierName
                    );
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error calling Gemini for land price estimate; falling back to deterministic tier calibration.");
        }

        return ComputeDeterministicTierEstimate(distanceKm, tierName, resolvedDistrict, landUsage);
    }

    private static (double DistanceKm, string TierName) ClassifyMicroMarketTier(double lat, double lon, string district)
    {
        var (centerLat, centerLon) = district switch
        {
            "Chennai" or "Chengalpattu" or "Tiruvallur" or "Kanchipuram" => (13.0827, 80.2707),
            "Coimbatore" => (11.0168, 76.9558),
            "Erode" => (11.3410, 77.7172),
            "Tiruppur" => (11.1085, 77.3411),
            "Salem" => (11.6643, 78.1460),
            "Madurai" => (9.9252, 78.1198),
            "Tiruchirappalli" or "Trichy" => (10.7905, 78.7047),
            _ => (11.0168, 76.9558)
        };

        var distanceKm = CalculateHaversineDistanceKm(lat, lon, centerLat, centerLon);

        string tier = distanceKm switch
        {
            <= 6.0 => "Tier 1: Prime City Core",
            <= 15.0 => "Tier 2: Developing Suburban / IT Corridor",
            <= 28.0 => "Tier 3: Outer Township / Growth Corridor",
            _ => "Tier 4: Rural Village / Agricultural Outskirt"
        };

        return (distanceKm, tier);
    }

    private static double CalculateHaversineDistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371.0;
        var dLat = (lat2 - lat1) * Math.PI / 180.0;
        var dLon = (lon2 - lon1) * Math.PI / 180.0;
        var a = Math.Sin(dLat / 2.0) * Math.Sin(dLat / 2.0) +
                Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                Math.Sin(dLon / 2.0) * Math.Sin(dLon / 2.0);
        var c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
        return R * c;
    }

    private static CleanLandEstimateResult ComputeDeterministicTierEstimate(
        double distanceKm, string tierName, string district, LandUsageType landUsage)
    {
        decimal districtMult = district switch
        {
            "Chennai" or "Chengalpattu" or "Kanchipuram" or "Tiruvallur" => 2.0m,
            "Coimbatore" => 1.0m,
            "Tiruppur" or "Erode" or "Salem" or "Madurai" or "Tiruchirappalli" => 0.85m,
            _ => 0.60m
        };

        decimal baseRate = distanceKm switch
        {
            <= 6.0 => 6_500_000m,
            <= 15.0 => 2_500_000m,
            <= 28.0 => 1_200_000m,
            _ => 400_000m
        };

        decimal usageMult = landUsage switch
        {
            LandUsageType.Residential => 1.0m,
            LandUsageType.Commercial => 1.8m,
            LandUsageType.Industrial => 0.85m,
            LandUsageType.MixedUse => 1.25m,
            LandUsageType.AgriculturalWet => 0.20m,
            LandUsageType.AgriculturalDry => 0.15m,
            _ => 1.0m
        };

        decimal estRate = Math.Round(baseRate * districtMult * usageMult, 2);
        decimal minRate = Math.Round(estRate * 0.90m, 2);
        decimal maxRate = Math.Round(estRate * 1.10m, 2);

        decimal perSqFt = Math.Round(estRate / 435.6m, 2);
        decimal minSqFt = Math.Round(minRate / 435.6m, 2);
        decimal maxSqFt = Math.Round(maxRate / 435.6m, 2);
        decimal perAcre = Math.Round(estRate * 75m, 2);

        string summary = $"Indicative valuation for {tierName} ({distanceKm:F1} km from {district} hub).";

        return new CleanLandEstimateResult(
            EstimatedRatePerCent: estRate,
            MinRatePerCent: minRate,
            MaxRatePerCent: maxRate,
            RatePerSqFt: perSqFt,
            MinRatePerSqFt: minSqFt,
            MaxRatePerSqFt: maxSqFt,
            RatePerAcre: perAcre,
            MarketSummary: summary,
            TierClassification: tierName
        );
    }

    private async Task<string?> CallGeminiRawAsync(string prompt, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_apiKey)) return null;

        var requestBody = new
        {
            contents = new[]
            {
                new
                {
                    parts = new[]
                    {
                        new { text = prompt }
                    }
                }
            },
            generationConfig = new
            {
                responseMimeType = "application/json",
                temperature = 0.0,
                seed = 42
            }
        };

        var endpoint = $"{_baseUrl.TrimEnd('/')}/models/{_model}:generateContent";
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(requestBody, options: JsonOpts)
        };
        httpRequest.Headers.Add("x-goog-api-key", _apiKey);

        using var response = await _httpClient.SendAsync(httpRequest, ct);
        if (!response.IsSuccessStatusCode) return null;

        var root = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOpts, ct);
        if (!root.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            return null;

        var firstCandidate = candidates[0];
        if (!firstCandidate.TryGetProperty("content", out var content) ||
            !content.TryGetProperty("parts", out var parts) ||
            parts.GetArrayLength() == 0)
            return null;

        return parts[0].GetProperty("text").GetString();
    }

    private static string CleanJsonResponse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var trimmed = text.Trim();

        if (trimmed.StartsWith("```json", StringComparison.OrdinalIgnoreCase))
        {
            var endIdx = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (endIdx > 7)
            {
                return trimmed.Substring(7, endIdx - 7).Trim();
            }
        }
        else if (trimmed.StartsWith("```", StringComparison.OrdinalIgnoreCase))
        {
            var endIdx = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (endIdx > 3)
            {
                return trimmed.Substring(3, endIdx - 3).Trim();
            }
        }

        var firstBrace = trimmed.IndexOf('{');
        var lastBrace = trimmed.LastIndexOf('}');
        if (firstBrace >= 0 && lastBrace > firstBrace)
        {
            return trimmed.Substring(firstBrace, lastBrace - firstBrace + 1).Trim();
        }

        return trimmed;
    }

    // Legacy interfaces are retained for callers. Listing prices are extracted and
    // checked against authorized source content by LandMarketResearchService.
    public Task<LiveMarketCompsDto?> FetchLiveMarketCompsWithGroundingAsync(
        double latitude, double longitude, string localityName, string districtName,
        LandUsageType landUsage, List<string>? landmarks, GuidelineReferenceDto? guidelineBenchmark,
        CancellationToken ct = default) => Task.FromResult<LiveMarketCompsDto?>(null);

    public Task<CrossVerifiedPriceResultDto?> CrossVerifyIndicativeMarketPriceAsync(
        CalculateEstimateRequest request, GuidelineReferenceDto? guidelineBenchmark,
        AskingPriceReferenceDto? askingPriceReference, CancellationToken ct = default)
        => Task.FromResult<CrossVerifiedPriceResultDto?>(null);
}
