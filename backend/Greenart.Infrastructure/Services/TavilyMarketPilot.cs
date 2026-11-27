using System.Globalization;
using System.Text.RegularExpressions;
using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Application.MarketResearch;
using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;

namespace Greenart.Infrastructure.Services;

public sealed record PilotLocation(double Latitude, double Longitude, string Locality, string? Taluk, string District, string State);
public sealed record PilotSourceGrant(string Url, string RightsReference, bool ProcessingAuthorized,
    bool DisplayAuthorized, bool ExtractionAuthorized = false);
public sealed record PilotRate(decimal PerCent, decimal PerSqFt, decimal PerAcre);
public sealed record PilotObservation(string SourceUrl, string Location, DateTime? Date, decimal AskingPriceInr,
    decimal Extent, string AreaUnit, double? DistanceMeters, PilotRate Rate);
public sealed record PilotMarketResult(string Status, string? Confidence, PilotRate? Low, PilotRate? Central,
    PilotRate? High, int UsefulObservations, IReadOnlyList<PilotObservation> Evidence, int ConflictingSources);
public sealed record PilotCombinedResult(TavilyExtractResult Extract, int GrantedSources,
    PilotGeminiResult? Gemini, PilotMarketResult Market);
public sealed record TavilyLiveResearchResult(string Status, TavilySearchResult? Search, TavilyExtractResult? Extract,
    PilotGeminiResult? Gemini, PilotMarketResult Market, int SearchResultCount, int AuthorizedSourceCount,
    IReadOnlyList<string> DiscoveredDomains);

public sealed partial class TavilyMarketPilot
{
    private readonly TavilySearchService tavily;
    private readonly LandMarketResearchService gemini;

    public TavilyMarketPilot(TavilySearchService tavily, LandMarketResearchService gemini)
    {
        this.tavily = tavily;
        this.gemini = gemini;
    }

    public const int MaxSources = 2;
    private const string ExtentPattern = @"(?<![\d.,])(?<area>\d[\d,]*(?:\.\d+)?)\s*(?<unit>sq\.?\s*(?:ft|yd|m)|square (?:feet|yards|metres)|cents?|acres?|grounds?|hectares?)\b";
    private const string ListingDateLabel = @"\b(?:date listed|date posted|listing date|listed on|listed|posted on|posted|published on|published|date of listing)\s*[:|–-]?\s*";
    private const string TotalPriceLabel = @"\b(?:total asking price|total price|asking price)\s*[:|–-]?\s*";
    private const string NonAskingPriceLabel = @"\b(?:guideline value|guideline price|government value|stamp duty value|reserve price|registered sale price|transaction price|sold for)\s*[:|–-]?\s*";
    private const string MoneyPattern = @"(?:(?:₹|INR|Rs\.?)\s*\d[\d,.]*(?:\s*(?:crores?|cr\b|lakhs?|lacs?|L\b))?|\b\d[\d,.]*\s*(?:crores?|cr\b|lakhs?|lacs?|L\b))";
    private const string CoordinatePair = @"(?<![\d.])\d{1,2}\.\d{3,}(?:\s*[,/]\s*|\s+)(?:(?:longitude|lon|lng)\s*:\s*)?\d{1,3}\.\d{3,}";

    public static string Query(PilotLocation pin, LandUsageType category) =>
        $"{LandSearchLabel(category)} for sale {SearchLocation(pin)} asking price extent cent acre listing date";

    private static string SearchLocation(PilotLocation pin)
    {
        if (!double.IsFinite(pin.Latitude) || !double.IsFinite(pin.Longitude) ||
            !TamilNaduGeoBounds.IsWithinTamilNadu(pin.Latitude, pin.Longitude) ||
            string.IsNullOrWhiteSpace(pin.Locality) || pin.Locality.Length > 100 ||
            pin.Taluk?.Length > 100 || !TamilNaduGeoBounds.IsValidTamilNaduDistrict(pin.District) ||
            !string.Equals(pin.State, "Tamil Nadu", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("A valid Tamil Nadu pin and locality are required.", nameof(pin));

        return string.Join(" ", new[] { pin.Locality, pin.Taluk, pin.District, pin.State }
            .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));
    }

    private static string LandSearchLabel(LandUsageType category) => category switch
    {
        LandUsageType.Residential => "residential plot land",
        LandUsageType.Commercial => "commercial land",
        LandUsageType.AgriculturalDry => "dry agricultural punjai land",
        LandUsageType.AgriculturalWet => "wet agricultural nanjai land",
        LandUsageType.Industrial => "industrial land",
        _ => throw new ArgumentException("Unsupported land category.", nameof(category))
    };

    public static bool UsableGrant(PilotSourceGrant grant) =>
        grant.ExtractionAuthorized && grant.ProcessingAuthorized && grant.DisplayAuthorized &&
        grant.RightsReference?.Trim().Length is >= 20 and <= 1000 && SafePilotUrl(grant.Url);

    public static bool SafePilotUrl(string url) => SafeMarketEvidenceRetriever.IsPublicUrl(url) &&
        Uri.TryCreate(url, UriKind.Absolute, out var parsed) && parsed.Query == "" && parsed.Fragment == "";

    public async Task<PilotCombinedResult> RunAsync(PilotLocation pin, LandUsageType category,
        IReadOnlyList<PilotSourceGrant> grants, CancellationToken ct)
    {
        _ = Query(pin, category);
        var urls = grants.Where(g => g != null && UsableGrant(g)).Select(g => g.Url).Distinct(StringComparer.Ordinal).ToArray();
        if (urls.Length is < 1 or > MaxSources)
            throw new ArgumentException($"Provide between one and {MaxSources} explicit source grants.", nameof(grants));
        if (!gemini.IsConfigured) throw new InvalidOperationException("Gemini is unavailable for authorized-source analysis.");
        var (extract, available) = await tavily.ExtractAsync(urls, ct);
        var now = DateTime.UtcNow;
        var originals = available.ToDictionary(hit => hit.Url,
            hit => new RetrievedMarketSource("Retrieved", hit.Url, hit.Content, now), StringComparer.Ordinal);
        var call = available.Length > 0 ? await gemini.ExtractPilotAsync(pin, (int)category, available, ct) : null;
        return new(extract, urls.Length,
            call == null ? null : call with { Evidence = [] },
            Calculate(pin, category, call?.Evidence ?? [], originals, now));
    }

    public async Task<TavilyLiveResearchResult> SearchAndAnalyzeAsync(PilotLocation pin, LandUsageType category,
        TavilyLiveSourceRules rules, bool allowExtract, int radiusMeters, int maxAgeDays, CancellationToken ct)
    {
        var discovery = await DiscoverAsync(Query(pin, category), rules, ct);
        TavilyExtractResult? extract = null;
        TavilyLiveResearchResult Unavailable(string status) =>
            new(status, discovery.Search, extract, null, new("Unavailable", null, null, null, null, 0, [], 0),
                discovery.SearchResultCount, discovery.Candidates.Length, discovery.DiscoveredDomains);
        if (discovery.Status != "Success") return Unavailable(discovery.Status);
        if (!gemini.IsConfigured) return Unavailable("GeminiNotConfigured");
        var sources = discovery.Candidates.Where(h => HasSearchEvidence(h, pin)).Take(MaxSources).ToList();
        if (allowExtract && sources.Count == 0)
        {
            var urls = discovery.Candidates.Where(h => rules.Match(h.Url).Extract).Select(h => h.Url).Take(MaxSources).ToArray();
            if (urls.Length != 0)
            {
                var detailed = await tavily.ExtractAsync(urls, ct);
                extract = detailed.Summary;
                sources.AddRange(detailed.Sources.Where(h => HasSearchEvidence(h, pin)));
            }
        }
        if (sources.Count == 0)
            return Unavailable(extract is { Status: not ("Success" or "NoEligibleExtracts") } ? extract.Status : "NoEligibleEvidence");

        var now = DateTime.UtcNow;
        var originals = sources.ToDictionary(hit => hit.Url,
            hit => new RetrievedMarketSource("Retrieved", hit.Url, hit.Content, now), StringComparer.Ordinal);
        var call = await gemini.ExtractPilotAsync(pin, (int)category, sources, ct, allowPartialLocationAndDate: true);
        var market = Calculate(pin, category, call.Evidence, originals, now, radiusMeters, maxAgeDays, allowPartialLocationAndDate: true);
        return new(call.Status == "Success" ? market.Status : call.Status, discovery.Search, extract, call with { Evidence = [] }, market,
            discovery.SearchResultCount, discovery.Candidates.Length, discovery.DiscoveredDomains);
    }

    private sealed record Discovery(string Status, TavilySearchResult? Search, int SearchResultCount,
        TavilyHit[] Candidates, string[] DiscoveredDomains);

    private async Task<Discovery> DiscoverAsync(string query, TavilyLiveSourceRules rules, CancellationToken ct, bool aggregate = false)
    {
        if (!tavily.IsConfigured) return new("TavilyNotConfigured", null, 0, [], []);
        string[] domains = aggregate ? [] : rules.SearchDomains;
        var excluded = rules.ExcludedSearchDomains;
        var included = domains.Where(host => rules.AllowsSearchHost(host, domains)).ToArray();
        if (excluded.Length > 150 || (domains.Length > 0 && included.Length == 0))
            return new("SearchScopeUnavailable", null, 0, [], []);

        var search = await tavily.SearchAsync(query, included, ct, excluded);
        var summary = search with { Hits = [] };
        if (search.Status != "Success") return new(search.Status, summary, 0, [], []);

        var discoverable = search.Hits.Select(h => (Url: TavilyLiveSourceRules.GetListingUrl(h.Url), h.Content, h.Title))
            .Where(h => h.Url != null).Select(h => (Hit: new TavilyHit(h.Url!, h.Content, h.Title), Host: new Uri(h.Url!).IdnHost))
            .Where(h => rules.AllowsSearchHost(h.Host, included)).ToArray();
        var discovered = discoverable.Select(h => h.Host).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (aggregate)
            return new("Success", summary, search.Hits.Count, discoverable.Select(h => h.Hit).ToArray(), discovered);

        var candidates = discoverable.Select(h => h.Hit).Where(h => rules.Match(h.Url).CanAnalyze)
            .GroupBy(h => h.Url, StringComparer.Ordinal)
            .Select(g => new TavilyHit(g.Key, string.Join("\n", g.Select(h => h.Content).Distinct(StringComparer.Ordinal)), g.First().Title))
            .ToArray();
        var status = candidates.Length > 0 ? "Success" : search.Hits.Count > 0 ? "SourcePermissionsMissing" : "NoEligibleEvidence";
        return new(status, summary, search.Hits.Count, candidates, discovered);
    }

    public static PilotMarketResult Calculate(PilotLocation pin, LandUsageType category,
        IReadOnlyList<MarketEvidenceCandidate> evidence, IReadOnlyDictionary<string, RetrievedMarketSource> originals, DateTime now,
        int radiusMeters = 1000, int maxAgeDays = 90, bool allowPartialLocationAndDate = false)
    {
        var input = new LandResearchInput(Guid.Empty, pin.Latitude, pin.Longitude, pin.Locality, pin.District,
            pin.Taluk ?? "", category, null, "", radiusMeters, "", "");
        var references = originals.Keys.ToHashSet(StringComparer.Ordinal);
        var conflicting = evidence.OfType<PilotGeminiEvidence>()
            .Where(item => item.Contradictions is { Length: > 0 } && references.Contains(item.SourceUrl))
            .Select(item => item.SourceUrl).ToHashSet(StringComparer.Ordinal);
        var assessments = new List<MarketEvidenceAssessment>();
        foreach (var observation in evidence)
        {
            if (observation == null || observation.Area < 0.000001m || string.IsNullOrEmpty(observation.SourceUrl) ||
                !originals.TryGetValue(observation.SourceUrl, out var source) ||
                !SpecificAgriculturalCategory(category, observation.CategoryQuote) ||
                HasUnitPrice(observation.PriceQuote, source.Text) || IsNonAskingAmount(source.Text, observation.AskingPrice) ||
                (allowPartialLocationAndDate && observation.Latitude == null && observation.Longitude == null &&
                    Regex.IsMatch(MarketEvidenceValidator.Text(source.Text), CoordinatePair, RegexOptions.IgnoreCase)) ||
                !HasSupportedDate(observation, source.Text, allowPartialLocationAndDate))
                continue;
            var assessment = MarketEvidenceValidator.Validate(observation, source, input, references,
                assessments.Count + 1, now, maxAgeDays, allowPartialLocationAndDate);
            if (assessment.Status != "EligibleAskingObservation") continue;
            if (HasConflictingExtent(source.Text, assessment.AreaSqFt!.Value) ||
                HasConflictingTotal(source.Text, observation.AskingPrice)) conflicting.Add(observation.SourceUrl);
            assessments.Add(assessment);
        }
        foreach (var source in assessments.GroupBy(e => e.ResolvedUrl, StringComparer.Ordinal))
            if (source.Select(e => (e.AreaSqFt, e.Observation.AskingPrice, e.Observation.ObservationDate?.Date,
                e.Observation.Latitude, e.Observation.Longitude)).Distinct().Skip(1).Any()) conflicting.Add(source.Key);
        if (allowPartialLocationAndDate)
        {
            foreach (var group in assessments.Where(a => a.DistanceMeters.HasValue)
                         .GroupBy(a => (a.Observation.Latitude, a.Observation.Longitude, a.AreaSqFt)))
                if (group.Select(a => a.Observation.AskingPrice).Distinct().Skip(1).Any())
                    conflicting.UnionWith(group.Select(a => a.ResolvedUrl));
        }
        assessments.RemoveAll(a => conflicting.Contains(a.ResolvedUrl));
        MarketEvidenceValidator.Deduplicate(assessments);
        var ordered = assessments.Where(e => e.Status == "EligibleAskingObservation")
            .Select(e => (Evidence: e, PricePerSqFt: e.Observation.AskingPrice / e.AreaSqFt!.Value))
            .OrderBy(e => e.PricePerSqFt).ToArray();
        var accepted = ordered.Select(item =>
        {
            var e = item.Evidence;
            var date = e.Observation.ObservationDate is DateTime listed ? DateTime.SpecifyKind(listed.Date, DateTimeKind.Utc) : (DateTime?)null;
            return new PilotObservation(e.ResolvedUrl,
                pin.Locality + ", " + pin.District, date, e.Observation.AskingPrice,
                e.Observation.Area, e.Observation.AreaUnit, e.DistanceMeters, Rate(item.PricePerSqFt));
        }).ToArray();
        if (accepted.Length == 0) return new("Unavailable", null, null, null, null, 0, [], conflicting.Count);
        if (accepted.Length == 1) return new("Available", "Low", null, accepted[0].Rate, null, 1, accepted, conflicting.Count);
        var middle = accepted.Length / 2;
        var central = accepted.Length % 2 != 0 ? accepted[middle].Rate :
            Rate((ordered[middle - 1].PricePerSqFt + ordered[middle].PricePerSqFt) / 2m);
        var confidence = accepted.All(x => x.Date.HasValue && x.DistanceMeters.HasValue) ? "Indicative" : "Low";
        return new("Available", confidence, accepted[0].Rate, central, accepted[^1].Rate, accepted.Length, accepted, conflicting.Count);
    }

    private static PilotRate Rate(decimal perSqFt) =>
        new(Math.Round(perSqFt * LandArea.SqFtPerCent, 2), Math.Round(perSqFt, 2),
            Math.Round(perSqFt * LandArea.SqFtPerAcre, 2));

    private static bool HasConflictingExtent(string text, decimal supportedSqFt)
    {
        foreach (Match match in Regex.Matches(MarketEvidenceValidator.Text(text), ExtentPattern, RegexOptions.IgnoreCase))
        {
            if (!decimal.TryParse(match.Groups["area"].Value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture, out var amount) || amount <= 0 || amount > 100000000) continue;
            var unit = match.Groups["unit"].Value;
            var squareYards = unit.Contains("yd", StringComparison.OrdinalIgnoreCase) || unit.Contains("yard", StringComparison.OrdinalIgnoreCase);
            if (squareYards && amount > 100000000m / 9m) return true;
            var comparison = squareYards ? MarketEvidenceValidator.AreaSqFt(amount * 9m, "sqft") : MarketEvidenceValidator.AreaSqFt(amount, unit);
            // Allow for displayed unit rounding. Competing figures outside this tolerance need human confirmation.
            if (Math.Abs(comparison - supportedSqFt) > Math.Max(1m, supportedSqFt / 100m)) return true;
        }
        return false;
    }

    private static bool HasSearchEvidence(TavilyHit hit, PilotLocation pin)
    {
        var text = MarketEvidenceValidator.Text(hit.Content);
        return text.Contains(pin.Locality, StringComparison.OrdinalIgnoreCase) &&
            text.Contains(pin.District, StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(text, ExtentPattern, RegexOptions.IgnoreCase) && Regex.IsMatch(text, MoneyPattern, RegexOptions.IgnoreCase) &&
            (HasPotentialListingDate(text) || Regex.IsMatch(text, CoordinatePair, RegexOptions.IgnoreCase));
    }

    private static bool HasConflictingTotal(string content, decimal amount) => Regex.Matches(MarketEvidenceValidator.Text(content),
        TotalPriceLabel + "(?<amount>" + MoneyPattern + ")", RegexOptions.IgnoreCase).Any(m =>
            !HasUnitPrice(m.Groups["amount"].Value, content) && !MarketEvidenceValidator.SupportsPrice(m.Groups["amount"].Value, amount));

    private static bool IsNonAskingAmount(string content, decimal amount) => Regex.Matches(MarketEvidenceValidator.Text(content),
        NonAskingPriceLabel + "(?<amount>" + MoneyPattern + ")", RegexOptions.IgnoreCase)
        .Any(m => MarketEvidenceValidator.SupportsPrice(m.Groups["amount"].Value, amount));

    private static bool HasUnitPrice(string quote, string original)
    {
        if (string.IsNullOrWhiteSpace(quote) || quote.Length > 500) return true;
        const string unit = @"(?:/|\bper\b)\s*(?:cents?|acres?|sq\.?\s*(?:ft|m)|square|grounds?|hectares?|kuzhi)";
        var price = MarketEvidenceValidator.Text(quote);
        return Regex.IsMatch(price, unit, RegexOptions.IgnoreCase) ||
            Regex.IsMatch(MarketEvidenceValidator.Text(original), Regex.Escape(price) + @"\s*" + unit, RegexOptions.IgnoreCase);
    }

    private static bool HasSupportedDate(MarketEvidenceCandidate observation, string original, bool allowMissing)
    {
        var quote = observation.DateQuote;
        var text = MarketEvidenceValidator.Text(original);
        if (allowMissing && observation.ObservationDate == null)
            return string.IsNullOrWhiteSpace(quote) && !HasPotentialListingDate(text);
        if (string.IsNullOrWhiteSpace(quote) || quote.Length > 100) return false;
        return Regex.IsMatch(text, ListingDateLabel + Regex.Escape(MarketEvidenceValidator.Text(quote)) + @"(?!\d)", RegexOptions.IgnoreCase);
    }

    private static bool HasPotentialListingDate(string text) => Regex.IsMatch(text,
        ListingDateLabel + @"(?:\d|yesterday\b|today\b|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+\d)", RegexOptions.IgnoreCase);

    private static bool SpecificAgriculturalCategory(LandUsageType category, string quote) => category switch
    {
        LandUsageType.AgriculturalDry => Regex.IsMatch(quote ?? "", @"\b(?:dry|punjai)\b|புஞ்சை", RegexOptions.IgnoreCase),
        LandUsageType.AgriculturalWet => Regex.IsMatch(quote ?? "", @"\b(?:wet|nanjai)\b|நஞ்சை", RegexOptions.IgnoreCase),
        _ => true
    };
}
