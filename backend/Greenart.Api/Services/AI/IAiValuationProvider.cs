using System.Text.Json;
using System.Text.Json.Serialization;
using Greenart.Api.Configuration;
using Greenart.Api.Models;

namespace Greenart.Api.Services.AI;

public interface IAiValuationProvider
{
    Task<AiValuationResult> GenerateValuationAsync(
        ValuationContext context,
        CancellationToken cancellationToken);
}

public interface IAiProviderSelector
{
    (IAiValuationProvider? Provider, AiFailureKind FailureKind, string? ErrorMessage) SelectConfiguredProvider();
}

public sealed class AiProviderSelector(
    AiOptions aiOptions,
    OpenAiValuationProvider openAiProvider,
    ClaudeValuationProvider claudeProvider) : IAiProviderSelector
{
    public (IAiValuationProvider? Provider, AiFailureKind FailureKind, string? ErrorMessage) SelectConfiguredProvider()
    {
        var (isValid, errorMessage) = aiOptions.ValidateSelectedProvider();
        if (!isValid)
        {
            var kind = aiOptions.GetSelectedProvider() == SelectedAiProvider.None
                ? AiFailureKind.ProviderNotConfigured
                : AiFailureKind.MissingApiKey;
            return (null, kind, errorMessage);
        }

        return aiOptions.GetSelectedProvider() switch
        {
            SelectedAiProvider.OpenAI => (openAiProvider, AiFailureKind.None, null),
            SelectedAiProvider.Claude => (claudeProvider, AiFailureKind.None, null),
            _ => (null, AiFailureKind.ProviderNotConfigured, "AI_PROVIDER is not configured.")
        };
    }
}

/// <summary>
/// Normalizes structured JSON payloads from either OpenAI or Claude into the common AiValuationResult contract.
/// </summary>
public static class AiValuationJsonNormalizer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public static bool TryNormalize(
        string rawText,
        string providerName,
        List<AiSourceReference> toolCitations,
        AiProviderDiagnostics diagnostics,
        out AiValuationResult result,
        out string? parseError)
    {
        result = new AiValuationResult
        {
            ProviderName = providerName,
            Diagnostics = diagnostics,
            Citations = DeduplicateSources(toolCitations)
        };

        var jsonText = ExtractJsonObject(rawText);
        if (string.IsNullOrWhiteSpace(jsonText))
        {
            parseError = "AI response did not contain a valid JSON object.";
            return false;
        }

        try
        {
            var payload = JsonSerializer.Deserialize<AiPayloadDto>(jsonText, JsonOptions);
            if (payload is null)
            {
                parseError = "Deserialized AI payload was null.";
                return false;
            }

            result.IsSuccess = true;
            result.Categories = (payload.Categories ?? [])
                .Select(c => new AiCategoryEstimate
                {
                    LandCategory = c.LandCategory ?? string.Empty,
                    Status = c.Status ?? "Unavailable",
                    LowPerCent = c.LowPerCent,
                    CentralPerCent = c.CentralPerCent,
                    HighPerCent = c.HighPerCent,
                    Confidence = c.Confidence,
                    EstimationBasis = c.EstimationBasis,
                    Sources = MergeCategorySources(c.Sources, toolCitations)
                })
                .ToList();

            if (payload.DevelopmentAssessment is not null)
            {
                result.DevelopmentAssessment = new AiDevelopmentAssessment
                {
                    Status = NormalizeDevelopmentStatus(payload.DevelopmentAssessment.Status),
                    Summary = payload.DevelopmentAssessment.Summary,
                    Confidence = payload.DevelopmentAssessment.Confidence,
                    GrowthIndicators = payload.DevelopmentAssessment.GrowthIndicators?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList() ?? [],
                    Sources = DeduplicateSources((payload.DevelopmentAssessment.Sources ?? []).Select(ToSourceRef))
                };
            }

            result.NearbyComparisons = (payload.NearbyComparisons ?? [])
                .Select(n => new AiNearbyComparison
                {
                    Locality = n.Locality,
                    LandType = n.LandType,
                    ApproximateDistance = n.ApproximateDistance,
                    PropertyExtent = n.PropertyExtent,
                    TotalAskingPriceInr = n.TotalAskingPriceInr,
                    OriginalPriceUnit = n.OriginalPriceUnit,
                    SourceUrl = n.SourceUrl,
                    ListingDate = n.ListingDate
                })
                .ToList();

            result.LocationAdvantages = payload.LocationAdvantages?
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList() ?? [];

            if (payload.MarketConsiderations is not null)
            {
                result.MarketConsiderations = new AiMarketConsiderations
                {
                    AskingPriceSummary = payload.MarketConsiderations.AskingPriceSummary,
                    IndicativeMarketValue = payload.MarketConsiderations.IndicativeMarketValue,
                    ExpectedSellingPrice = payload.MarketConsiderations.ExpectedSellingPrice,
                    BuyerNegotiation = payload.MarketConsiderations.BuyerNegotiation,
                    SellerPricing = payload.MarketConsiderations.SellerPricing
                };
            }

            parseError = null;
            return true;
        }
        catch (JsonException ex)
        {
            parseError = $"Failed to parse AI JSON payload: {ex.Message}";
            return false;
        }
    }

    private static List<AiSourceReference> MergeCategorySources(
        List<AiSourceDto>? categorySources,
        List<AiSourceReference> toolCitations)
    {
        var merged = new List<AiSourceReference>();
        if (categorySources is not null)
        {
            merged.AddRange(categorySources.Select(ToSourceRef));
        }

        // Only attach verified tool citations if the category didn't list specific ones and has an Available status
        // (ValidationService will still enforce that Available categories have valid URLs).
        if (merged.Count == 0 && toolCitations.Count > 0)
        {
            merged.AddRange(toolCitations);
        }

        return DeduplicateSources(merged);
    }

    private static AiSourceReference ToSourceRef(AiSourceDto dto) => new()
    {
        Title = dto.Source ?? dto.Title ?? ExtractDomain(dto.Url),
        Url = dto.Url?.Trim() ?? string.Empty,
        Portal = ExtractDomain(dto.Url),
        ObservationDate = dto.ObservationDate
    };

    private static List<AiSourceReference> DeduplicateSources(IEnumerable<AiSourceReference> sources)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<AiSourceReference>();
        foreach (var src in sources)
        {
            if (string.IsNullOrWhiteSpace(src.Url) ||
                !Uri.TryCreate(src.Url.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                continue;
            }

            var normalizedUrl = uri.ToString();
            if (!seen.Add(normalizedUrl))
            {
                continue;
            }

            list.Add(new AiSourceReference
            {
                Title = string.IsNullOrWhiteSpace(src.Title) ? uri.Host : src.Title.Trim(),
                Url = normalizedUrl,
                Portal = string.IsNullOrWhiteSpace(src.Portal) ? uri.Host : src.Portal.Trim(),
                ObservationDate = src.ObservationDate
            });
        }

        return list;
    }

    private static string ExtractDomain(string? url)
    {
        if (!string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return uri.Host;
        }

        return "Web Source";
    }

    private static string NormalizeDevelopmentStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return "Unknown";
        return status.Trim() switch
        {
            "Highly Developed" or "HighlyDeveloped" => "Highly Developed",
            "Rapidly Developing" or "RapidlyDeveloping" => "Rapidly Developing",
            "Moderately Developing" or "ModeratelyDeveloping" => "Moderately Developing",
            "Limited Development" or "LimitedDevelopment" => "Limited Development",
            _ => "Unknown"
        };
    }

    internal static string? ExtractJsonObject(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText)) return null;
        var trimmed = rawText.Trim();
        if (trimmed.StartsWith('{') && trimmed.EndsWith('}')) return trimmed;

        var start = trimmed.IndexOf('{');
        var end = trimmed.LastIndexOf('}');
        if (start >= 0 && end > start)
        {
            return trimmed[start..(end + 1)];
        }

        return null;
    }

    private sealed class AiPayloadDto
    {
        public AiDevelopmentDto? DevelopmentAssessment { get; set; }
        public List<AiCategoryDto>? Categories { get; set; }
        public List<AiNearbyDto>? NearbyComparisons { get; set; }
        public List<string>? LocationAdvantages { get; set; }
        public AiMarketConsiderationsDto? MarketConsiderations { get; set; }
    }

    private sealed class AiDevelopmentDto
    {
        public string? Status { get; set; }
        public string? Summary { get; set; }
        public string? Confidence { get; set; }
        public List<string>? GrowthIndicators { get; set; }
        public List<AiSourceDto>? Sources { get; set; }
    }

    private sealed class AiCategoryDto
    {
        public string? LandCategory { get; set; }
        public string? Status { get; set; }
        public decimal? LowPerCent { get; set; }
        public decimal? CentralPerCent { get; set; }
        public decimal? HighPerCent { get; set; }
        public string? Confidence { get; set; }
        public string? EstimationBasis { get; set; }
        public List<AiSourceDto>? Sources { get; set; }
    }

    private sealed class AiSourceDto
    {
        public string? Source { get; set; }
        public string? Title { get; set; }
        public string? Url { get; set; }
        public string? ObservationDate { get; set; }
    }

    private sealed class AiNearbyDto
    {
        public string? Locality { get; set; }
        public string? LandType { get; set; }
        public string? ApproximateDistance { get; set; }
        public string? PropertyExtent { get; set; }
        public decimal? TotalAskingPriceInr { get; set; }
        public string? OriginalPriceUnit { get; set; }
        public string? SourceUrl { get; set; }
        public string? ListingDate { get; set; }
    }

    private sealed class AiMarketConsiderationsDto
    {
        public string? AskingPriceSummary { get; set; }
        public string? IndicativeMarketValue { get; set; }
        public string? ExpectedSellingPrice { get; set; }
        public string? BuyerNegotiation { get; set; }
        public string? SellerPricing { get; set; }
    }
}
