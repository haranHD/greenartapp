using System.Globalization;
using System.Text.RegularExpressions;
using Greenart.Application.MarketResearch;
using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;

namespace Greenart.Infrastructure.Services;

public sealed record AreaMarketCitation(string Url, string Source, string? LicenseUrl);
public sealed record AreaMarketRange(LandUsageType Category, PilotRate Central, PilotRate Low, PilotRate High,
    string Confidence, string Basis, DateOnly ResearchDate, IReadOnlyList<AreaMarketCitation> Sources);
public sealed record TavilyAreaResearchResult(string Status, TavilySearchResult? Search, PilotGeminiResult? Gemini,
    IReadOnlyList<AreaMarketRange> Ranges, int SearchResultCount, int AuthorizedSourceCount,
    int RelevantSourceCount, IReadOnlyList<string> DiscoveredDomains);

public sealed partial class TavilyMarketPilot
{
    private const string RateUnitPattern = @"(?:/|\bper\b)\s*(?<unit>sq\.?\s*ft|square (?:foot|feet)|cents?|acres?|sq\.?\s*m|square metres?)\b";
    private const string AskingContext = @"\b(?:asking|listed for sale|for sale|sale listings)\b|விற்பனைக்கு";
    private const string NonMarketContext = @"\b(?:guideline values?|stamp duty|reserve prices?|transaction prices?|built[ -]?up area|apartments?)\b";
    private sealed record AreaSource(string Text, AreaSourceAttribution Attribution);
    private sealed record CheckedQuote(string Url, string Quote, string AmountQuote, decimal Amount, decimal Area, AreaSourceAttribution Attribution);

    public async Task<TavilyAreaResearchResult> SearchAreaAsync(PilotLocation pin, IReadOnlyList<LandUsageType> categories,
        TavilyLiveSourceRules rules, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(categories.Count, 1);
        var land = string.Join(" ", categories.Select(LandSearchLabel).Distinct(StringComparer.Ordinal));
        var query = $"{land} for sale {SearchLocation(pin)} asking price range per cent per square foot";
        var discovery = await DiscoverAsync(query, rules, ct, aggregate: true);
        var permitted = discovery.Candidates.Select(hit => (Hit: hit, Attribution: rules.GetAggregateAttribution(hit)))
            .Where(item => item.Attribution != null).ToArray();
        TavilyAreaResearchResult Result(string status, int relevant = 0, PilotGeminiResult? analysis = null,
            IReadOnlyList<AreaMarketRange>? ranges = null) => new(status, discovery.Search, analysis, ranges ?? [],
            discovery.SearchResultCount, permitted.Select(item => item.Hit.Url).Distinct(StringComparer.Ordinal).Count(),
            relevant, discovery.DiscoveredDomains);
        if (discovery.Status != "Success") return Result(discovery.Status);
        if (discovery.SearchResultCount == 0) return Result("NoEligibleEvidence");
        if (permitted.Length == 0) return Result("NoPermittedMarketEvidence");

        var eligible = permitted.Where(item => NamesLocality(item.Hit.Content, pin) &&
                Regex.IsMatch(item.Hit.Content, MoneyPattern, RegexOptions.IgnoreCase) &&
                Regex.IsMatch(item.Hit.Content, RateUnitPattern, RegexOptions.IgnoreCase))
            .DistinctBy(item => item.Hit.Url, StringComparer.Ordinal)
            .Take(MaxSources).ToArray();
        if (eligible.Length == 0) return Result("NoEligibleEvidence");
        if (!gemini.IsConfigured) return Result("GeminiNotConfigured", eligible.Length);

        var researchDate = DateOnly.FromDateTime(DateTime.UtcNow.AddMinutes(330));
        var (summary, proposals) = await gemini.AnalyzeAreaAsync(pin, categories,
            eligible.Select(item => item.Hit).ToArray(), researchDate, ct);
        if (summary.Status != "Success") return Result(summary.Status, eligible.Length, summary);

        var byUrl = eligible.ToDictionary(item => item.Hit.Url, item =>
            new AreaSource(MarketEvidenceValidator.Text(item.Hit.Content), item.Attribution!), StringComparer.Ordinal);
        var ranges = proposals.OfType<AreaGeminiRange>().GroupBy(item => item.LandCategory)
            .Where(group => group.Count() == 1)
            .Select(group => ValidateRange(group.Single(), byUrl, pin, categories, researchDate)).OfType<AreaMarketRange>().ToArray();
        return Result(ranges.Length > 0 ? "Available" : "NoEligibleEvidence", eligible.Length, summary, ranges);
    }

    private static AreaMarketRange? ValidateRange(AreaGeminiRange item, IReadOnlyDictionary<string, AreaSource> sources,
        PilotLocation pin, IReadOnlyList<LandUsageType> categories, DateOnly researchDate)
    {
        var category = (LandUsageType)item.LandCategory;
        if (item.Status != "Available" || !categories.Contains(category) ||
            !string.Equals(item.Locality?.Trim(), pin.Locality, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(item.District?.Trim(), pin.District, StringComparison.OrdinalIgnoreCase) ||
            item.Currency?.Trim().ToUpperInvariant() is not ("INR" or "₹" or "RS" or "RS.") ||
            item.Confidence is not ("Low" or "Moderate" or "High") ||
            string.IsNullOrWhiteSpace(item.EstimationBasis) || item.EstimationBasis.Length > 240 ||
            item.ResearchDate != researchDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ||
            item.MinimumPerCent is not decimal low || item.MaximumPerCent is not decimal high ||
            low <= 0 || high <= low || high > 1000000000m) return null;

        var lower = ReadQuote(item.LowerEvidence, sources, pin, category);
        var upper = ReadQuote(item.UpperEvidence, sources, pin, category);
        if (lower == null || upper == null) return null;

        const string rangeSeparator = @"\s*(?:-|–|—|\bto\b)\s*";
        var from = Regex.Escape(lower.AmountQuote);
        var to = Regex.Escape(upper.AmountQuote);
        var isPublished = item.Basis == "PublishedAskingRange";
        if (isPublished)
        {
            if (lower.Url != upper.Url || lower.Quote != upper.Quote || lower.Area != upper.Area ||
                !HasRate(lower.Quote, from + rangeSeparator + to, lower.Area)) return null;
        }
        else if (item.Basis != "ComparableAskingRates" || SamePublisher(lower.Url, upper.Url) ||
                 !HasRate(lower.Quote, from, lower.Area) || !HasRate(upper.Quote, to, upper.Area)) return null;

        if (!MatchesAmount(lower, inheritCurrency: false) || !MatchesAmount(upper, inheritCurrency: isPublished) ||
            !SupportsPerCent(lower, low) || !SupportsPerCent(upper, high) ||
            Math.Round(low / LandArea.SqFtPerCent, 2) <= 0 || Math.Round(low, 2) >= Math.Round(high, 2)) return null;

        var confidence = isPublished ? "Low" : item.Confidence == "High" ? "Moderate" : item.Confidence;
        var basis = isPublished ? "Published local asking-price range." : "Range from two distinct local asking-rate sources.";
        var citations = new[] { lower, upper }.DistinctBy(quote => quote.Url)
            .Select(quote => new AreaMarketCitation(quote.Url, quote.Attribution.Label, quote.Attribution.LicenseUrl)).ToArray();
        return new(category, Rate((low + high) / (2 * LandArea.SqFtPerCent)),
            Rate(low / LandArea.SqFtPerCent), Rate(high / LandArea.SqFtPerCent), confidence, basis, researchDate, citations);
    }

    private static CheckedQuote? ReadQuote(AreaRangeEvidence? item, IReadOnlyDictionary<string, AreaSource> sources,
        PilotLocation pin, LandUsageType category)
    {
        if (item?.SourceUrl == null || !sources.TryGetValue(item.SourceUrl, out var source) ||
            item.Amount is <= 0 or > 100000000000m) return null;
        var quote = MarketEvidenceValidator.Text(item.Quote ?? "");
        var amount = MarketEvidenceValidator.Text(item.AmountQuote ?? "");
        if (quote.Length is 0 or > 1000 || amount.Length is 0 or > 100 ||
            !source.Text.Contains(quote, StringComparison.OrdinalIgnoreCase) || !NamesLocality(quote, pin) ||
            !MatchesLandCategory(quote, category) || !Regex.IsMatch(quote, AskingContext, RegexOptions.IgnoreCase) ||
            Regex.IsMatch(quote, NonMarketContext, RegexOptions.IgnoreCase) ||
            category == LandUsageType.AgriculturalDry && SpecificAgriculturalCategory(LandUsageType.AgriculturalWet, quote) ||
            category == LandUsageType.AgriculturalWet && SpecificAgriculturalCategory(LandUsageType.AgriculturalDry, quote)) return null;

        var area = RateArea(item.Unit);
        return area == 0 ? null : new(item.SourceUrl, quote, amount, item.Amount, area, source.Attribution);
    }

    private static bool HasRate(string quote, string literal, decimal area) =>
        Regex.Matches(quote, @"(?<![\d.,])" + literal + @"\s*" + RateUnitPattern, RegexOptions.IgnoreCase)
            .Any(match => RateArea(match.Groups["unit"].Value) == area);

    private static bool SupportsPerCent(CheckedQuote quote, decimal perCent) =>
        Math.Round(quote.Amount * LandArea.SqFtPerCent / quote.Area, 2) == perCent;

    private static bool MatchesAmount(CheckedQuote quote, bool inheritCurrency) =>
        MarketEvidenceValidator.SupportsPrice(quote.AmountQuote, quote.Amount) ||
        (inheritCurrency && MarketEvidenceValidator.SupportsPrice("INR " + quote.AmountQuote, quote.Amount));

    private static bool SamePublisher(string left, string right) =>
        Publisher(left).Equals(Publisher(right), StringComparison.OrdinalIgnoreCase);

    private static string Publisher(string url)
    {
        var host = new Uri(url).IdnHost;
        return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
    }

    private static decimal RateArea(string? unit) => Regex.Replace((unit ?? "").Trim().ToLowerInvariant(), @"[.\s]", "") switch
    {
        "cent" or "cents" => LandArea.SqFtPerCent,
        "acre" or "acres" => LandArea.SqFtPerAcre,
        "sqft" or "squarefoot" or "squarefeet" => 1m,
        "sqm" or "squaremetre" or "squaremetres" => LandArea.SqFtPerSqMeter,
        _ => 0m
    };

    private static bool NamesLocality(string text, PilotLocation pin)
    {
        var normalized = MarketEvidenceValidator.Text(text);
        const string boundary = @"(?![\p{L}\p{M}\p{N}])";
        bool Named(string label, string qualifier = "") => Regex.IsMatch(normalized, @"(?<![\p{L}\p{M}\p{N}])" +
            Regex.Escape(label) + boundary + qualifier, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return Named(pin.Locality, @"(?!\s+(?:(?:main|bypass)\s+)?(?:road|highway)\b)") && Named(pin.District);
    }

    private static bool MatchesLandCategory(string text, LandUsageType category)
    {
        var pattern = category switch
        {
            LandUsageType.Residential => @"\bresidential\b|குடியிருப்பு",
            LandUsageType.Commercial => @"\bcommercial\b|வணிக",
            LandUsageType.Industrial => @"\bindustrial\b|தொழிற்",
            _ => @"\b(?:agricultur\w*|farm ?land|punjai|nanjai)\b|விவசாய|புஞ்சை|நஞ்சை"
        };
        return Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase) && SpecificAgriculturalCategory(category, text);
    }
}
