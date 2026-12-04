using System.Globalization;
using System.Text;
using Greenart.Api.Models;

namespace Greenart.Api.Services.Valuation;

public interface IValuationPromptService
{
    string BuildPrompt(ResolvedLocation location, AreaContextInfo areaContext, string researchDate);
}

public sealed class ValuationPromptService : IValuationPromptService
{
    private readonly string _template;

    public ValuationPromptService(IHostEnvironment environment)
    {
        var candidates = new[]
        {
            Path.Combine(environment.ContentRootPath, "Prompts", "LandValuationPrompt.txt"),
            Path.Combine(AppContext.BaseDirectory, "Prompts", "LandValuationPrompt.txt")
        };

        var promptPath = candidates.FirstOrDefault(File.Exists)
                         ?? throw new FileNotFoundException("Master prompt file Prompts/LandValuationPrompt.txt was not found.");

        _template = File.ReadAllText(promptPath);
    }

    public ValuationPromptService(string template)
    {
        _template = template;
    }

    public string BuildPrompt(ResolvedLocation location, AreaContextInfo areaContext, string researchDate)
    {
        var locality = SanitizeOrUnknown(location.Locality);
        var town = SanitizeOrUnknown(location.TownOrMunicipality);
        var taluk = SanitizeOrUnknown(location.Taluk);
        var district = SanitizeOrUnknown(location.District);
        var state = SanitizeOrUnknown(location.State);
        var altSpellings = BuildAlternativeSpellings(location.Locality);
        var nearbyLocalities = BuildNearbyLocalitiesSummary(location.NearbyLocalities);
        var searchQueries = BuildDynamicSearchQueries(location);
        var sanitizedAreaContext = SanitizePromptBlock(areaContext.PromptSummary);

        return _template
            .Replace("{{LOCALITY}}", locality, StringComparison.Ordinal)
            .Replace("{{TOWN_OR_MUNICIPALITY}}", town, StringComparison.Ordinal)
            .Replace("{{TALUK}}", taluk, StringComparison.Ordinal)
            .Replace("{{DISTRICT}}", district, StringComparison.Ordinal)
            .Replace("{{STATE}}", state, StringComparison.Ordinal)
            .Replace("{{LATITUDE}}", location.Latitude.ToString("F6", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{{LONGITUDE}}", location.Longitude.ToString("F6", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{{RESEARCH_DATE}}", researchDate, StringComparison.Ordinal)
            .Replace("{{ALTERNATIVE_SPELLINGS}}", altSpellings, StringComparison.Ordinal)
            .Replace("{{NEARBY_LOCALITIES}}", nearbyLocalities, StringComparison.Ordinal)
            .Replace("{{SEARCH_QUERIES}}", searchQueries, StringComparison.Ordinal)
            .Replace("{{AREA_CONTEXT}}", sanitizedAreaContext, StringComparison.Ordinal);
    }

    internal static string BuildAlternativeSpellings(string? locality)
    {
        var clean = SanitizeOrNull(locality);
        if (clean is null)
        {
            return "None";
        }

        var variants = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var replacements = new (string From, string To)[]
        {
            ("palayam", "pallayam"),
            ("pallayam", "palayam"),
            ("patti", "patty"),
            ("patty", "patti"),
            ("pettai", "pet"),
            ("puram", "pooram"),
            ("nagar", "nager"),
            ("th", "t"),
            ("dh", "d"),
            ("oo", "u"),
            ("ee", "i")
        };

        foreach (var (from, to) in replacements)
        {
            if (clean.Contains(from, StringComparison.OrdinalIgnoreCase))
            {
                var candidate = ReplaceCaseInsensitive(clean, from, to);
                if (!string.Equals(candidate, clean, StringComparison.OrdinalIgnoreCase))
                {
                    variants.Add(candidate);
                }
            }
        }

        return variants.Count == 0 ? "None" : string.Join(", ", variants.Take(4));
    }

    internal static string BuildDynamicSearchQueries(ResolvedLocation location)
    {
        var loc = SanitizeOrNull(location.Locality) ?? SanitizeOrNull(location.TownOrMunicipality) ?? SanitizeOrNull(location.District) ?? "Tamil Nadu";
        var taluk = SanitizeOrNull(location.Taluk);
        var district = SanitizeOrNull(location.District);
        var geoQual = string.Join(" ", new[] { loc, district ?? taluk }
            .Where(name => name is not null).Distinct(StringComparer.OrdinalIgnoreCase));
        var nearby = location.NearbyLocalities.Select(SanitizeOrNull).FirstOrDefault(n => n is not null);
        var agriQual = string.Join(" ", new[] { loc, nearby, taluk, district }
            .Where(name => name is not null).Distinct(StringComparer.OrdinalIgnoreCase));

        var sb = new StringBuilder();
        sb.AppendLine($"1. Residential: \"Residential plots for sale in {geoQual} price per cent\"");
        sb.AppendLine($"2. Agricultural Dry: \"Agricultural dry land for sale in {agriQual} price per acre\"");
        sb.AppendLine($"3. Agricultural Wet: \"Agricultural wet land nanjai for sale near {agriQual} price per acre\"");
        sb.AppendLine($"4. Commercial: \"Commercial land for sale near {agriQual} main road price\"");
        sb.AppendLine($"5. Industrial (when requested): \"Industrial land plots for sale near {agriQual} price\"");
        return sb.Append("Use resolved nearby markets and taluk as fallback terms: ").Append(agriQual).ToString();
    }

    private static string BuildNearbyLocalitiesSummary(List<string>? nearby)
    {
        if (nearby is null || nearby.Count == 0)
        {
            return "None resolved";
        }

        var cleaned = nearby
            .Select(SanitizeOrNull)
            .Where(x => x is not null)
            .Cast<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return cleaned.Count == 0 ? "None resolved" : string.Join(", ", cleaned);
    }

    private static string SanitizePromptBlock(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "No optional surrounding-area Google Places context was retrieved.";
        }

        return text
            .Replace("[no name]", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("unnamed road", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Trim();
    }

    private static string SanitizeOrUnknown(string? value) => SanitizeOrNull(value) ?? "Unknown";

    private static string? SanitizeOrNull(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Equals("[no name]", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("unnamed", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("unnamed road", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("null", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("undefined", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("n/a", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return trimmed;
    }

    private static string ReplaceCaseInsensitive(string input, string search, string replacement)
    {
        var idx = input.IndexOf(search, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return input;
        return string.Concat(input.AsSpan(0, idx), replacement, input.AsSpan(idx + search.Length));
    }
}
