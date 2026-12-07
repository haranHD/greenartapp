using System.Globalization;
using System.Text.RegularExpressions;
using Greenart.Api.Models;

namespace Greenart.Api.Services.Valuation;

public sealed record ValidatedComparable(
    AiNearbyComparison Raw,
    string CanonicalCategory,
    decimal ExtentCents,
    decimal PricePerCent,
    int GeographyRank,
    bool IsFresh,
    bool IsSourceVerified,
    bool HasUnitPriceMismatch,
    string EvidenceType);

public sealed record ComparableValidationSummary(
    List<ValidatedComparable> Validated,
    List<ValidatedComparable> EstimateSample,
    int CandidateCount,
    int RejectedCount,
    List<string> RejectionReasons,
    decimal? ComputedLowPerCent,
    decimal? ComputedCentralPerCent,
    decimal? ComputedHighPerCent,
    string RecommendedConfidence,
    string LocalityScope,
    string PrimaryEvidenceType,
    string ConfidenceReason);

public static class ComparableEvidenceValidator
{
    private const string NumberPattern = @"(?:\d{1,3}(?:,\d{2})*,\d{3}|\d{1,3}(?:,\d{3})+|\d+)(?:\.\d+)?";
    private const string ExtentPattern = @"(?<val>" + NumberPattern + @")\s*(?<unit>cents?|acres?|sq\.?\s*ft\.?|square\s*feet)";
    private static readonly Regex ExtentRegex = new(@"^(?:" + ExtentPattern + @")(?:\s*(?:,|and)?\s*(?<extra>\d+)\s*cents?)?$", RegexOptions.IgnoreCase);
    private static readonly Regex SourceExtentRegex = new(@"(?<![\d.,-])" + ExtentPattern + @"(?:\s*(?:,|and)?\s*\d+\s*cents?)?(?!\w)", RegexOptions.IgnoreCase);
    private static readonly Regex SourcePriceRegex = new(@"(?:₹\s*|\b(?:INR|Rs\.?)\s*)?(?<amount>" + NumberPattern +
        @")\s*(?<scale>crores?|cr\b|lakhs?|lacs?)\b|(?:₹\s*|\b(?:INR|Rs\.?)\s*)(?<amount>" + NumberPattern + @")(?!\d|[.,]\d)", RegexOptions.IgnoreCase);
    private static readonly Regex ListingIdRegex = new(@"\b(?:listing|property|ad)\s*(?:ID|#)\s*[:#]?\s*(?<id>[a-z0-9-]{4,})\b", RegexOptions.IgnoreCase);
    private static readonly Regex DistanceKmRegex = new(@"^(?:approximately\s+|~\s*)?(?<km>\d+(?:\.\d+)?)\s*km$", RegexOptions.IgnoreCase);

    internal static string? ReadListingId(string text)
    {
        var matches = ListingIdRegex.Matches(text);
        return matches.Count == 1 ? matches[0].Groups["id"].Value : null;
    }

    public static decimal? TryParseExtentInCents(string? extentText, string? fallbackUnit = null)
    {
        if (string.IsNullOrWhiteSpace(extentText))
            return null;

        var text = extentText.Trim();
        if (fallbackUnit is not null && Regex.IsMatch(text, "^" + NumberPattern + "$"))
            text += " " + fallbackUnit.Trim();

        var match = ExtentRegex.Match(text);
        if (!match.Success || !TryParseNumber(match.Groups["val"].Value, out var value) || value <= 0)
            return null;

        var unit = match.Groups["unit"].Value;
        var acres = unit.StartsWith("acre", StringComparison.OrdinalIgnoreCase);
        var extra = match.Groups["extra"];
        if (extra.Success)
        {
            if (!acres || value != decimal.Truncate(value) ||
                !TryParseNumber(extra.Value, out var extraCents) || extraCents >= PriceConverter.CentsPerAcre ||
                value > (decimal.MaxValue - extraCents) / PriceConverter.CentsPerAcre)
                return null;

            return value * PriceConverter.CentsPerAcre + extraCents;
        }

        if (acres)
            return value <= decimal.MaxValue / PriceConverter.CentsPerAcre ? value * PriceConverter.CentsPerAcre : null;

        return unit.StartsWith("cent", StringComparison.OrdinalIgnoreCase) ? value : value / PriceConverter.SqFtPerCent;
    }

    public static decimal? NormalizePricePerCent(decimal? total, string? extent, string? unit)
    {
        var cents = TryParseExtentInCents(extent, unit);
        if (total is not > 0 || cents is not > 0)
            return null;

        try
        {
            var rate = decimal.Round(total.Value / cents.Value, 2, MidpointRounding.AwayFromZero);
            return rate > 0 && rate < decimal.MaxValue / 50_000m ? rate : null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    private static bool TryParseNumber(string value, out decimal number) =>
        decimal.TryParse(value.Replace(",", "", StringComparison.Ordinal), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out number);

    public static string? NormalizeCategoryName(string? categoryOrType)
    {
        if (string.IsNullOrWhiteSpace(categoryOrType))
        {
            return null;
        }

        var s = categoryOrType.Trim().ToLowerInvariant();
        if (s.Contains("residential") || s.Contains("house site") || s.Contains("villa"))
        {
            return LandCategories.Residential;
        }
        if (s.Contains("commercial") || s.Contains("shop") || s.Contains("showroom"))
        {
            return LandCategories.Commercial;
        }
        if (s.Contains("industrial"))
        {
            return LandCategories.Industrial;
        }
        if (s == "agriculturalwet" || Regex.IsMatch(s, @"\b(wet|nanjai)\b"))
        {
            return LandCategories.AgriculturalWet;
        }
        if (s == "agriculturaldry" || Regex.IsMatch(s, @"\b(dry|punjai)\b"))
        {
            return LandCategories.AgriculturalDry;
        }

        return null;
    }

    public static bool IsDistrictCompatible(string? comparableDistrict, string? targetDistrict)
    {
        if (string.IsNullOrWhiteSpace(comparableDistrict) || string.IsNullOrWhiteSpace(targetDistrict))
        {
            return true;
        }

        var c = NormalizeDistrictToken(comparableDistrict);
        var t = NormalizeDistrictToken(targetDistrict);
        if (string.IsNullOrEmpty(c) || string.IsNullOrEmpty(t))
        {
            return true;
        }

        return c.Equals(t, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsUrlVerifiedAgainstCitations(string? url, IReadOnlyList<AiSourceReference> citations)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var targetUri) ||
            (targetUri.Scheme != Uri.UriSchemeHttp && targetUri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        if (citations.Count == 0)
        {
            // No tool-citation list supplied (e.g. offline/OpenAI fixture without URL annotations)
            return true;
        }

        var targetKey = NormalizeUrlKey(targetUri);
        foreach (var cit in citations)
        {
            if (Uri.TryCreate(cit.Url, UriKind.Absolute, out var citUri))
            {
                if (string.Equals(NormalizeUrlKey(citUri), targetKey, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(citUri.Host, targetUri.Host, StringComparison.OrdinalIgnoreCase) &&
                    targetUri.AbsolutePath.Length > 1 &&
                    citUri.AbsolutePath.Contains(targetUri.AbsolutePath, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static ComparableValidationSummary ValidateCategoryComparables(
        string categoryName,
        IReadOnlyList<AiNearbyComparison> allComparisons,
        ResolvedLocation targetLocation,
        IReadOnlyList<AiSourceReference> toolCitations,
        DateTime referenceUtc,
        IReadOnlyList<LandResearchEvidence>? researchEvidence = null)
    {
        var rejections = new List<string>();
        var seenListings = new HashSet<(string Host, string Id)>();
        var fingerprints = new Dictionary<(string District, string Locality, decimal Extent, decimal Price), List<(string Host, string Id)>>();
        var candidates = new List<ValidatedComparable>();
        var candidateCount = 0;

        foreach (var comp in allComparisons)
        {
            var explicitCategory = NormalizeCategoryName(comp.LandCategory);
            var typeCategory = NormalizeCategoryName(comp.LandType);
            if ((explicitCategory ?? typeCategory) != categoryName)
                continue;

            candidateCount++;
            var label = comp.Title ?? comp.Locality ?? "comparable";
            var geography = GeographyRank(comp, targetLocation);
            var extent = TryParseExtentInCents(comp.PropertyExtent, comp.OriginalExtentUnit);
            var sourceEvidence = researchEvidence?.FirstOrDefault(source => source.Id == comp.SourceEvidenceId);
            var total = comp.TotalAskingPriceInr ?? TotalFromUnitQuote(comp, extent);
            var pricePerCent = NormalizePricePerCent(total, comp.PropertyExtent, comp.OriginalExtentUnit);
            var evidenceType = comp.EvidenceType ?? "AdvertisedAskingPrice";

            string? rejection = null;
            if (researchEvidence is not null && sourceEvidence is null)
                rejection = "unknown or missing source evidence ID";
            else if (typeCategory is not null && typeCategory != categoryName)
                rejection = "land type conflicts with the requested category";
            else if (geography is null)
                rejection = $"location '{comp.Locality ?? "unknown"}' could not be linked to the target market";
            else if (evidenceType is not ("AdvertisedAskingPrice" or "VerifiedTransaction"))
                rejection = "source is not an individual asking-price or transaction record";
            else if (total is not > 0)
                rejection = "missing asking price or call for price";
            else if (pricePerCent is null)
                rejection = "missing, ambiguous or invalid extent or rate";
            else if (!HasCorroboratedListing(comp, categoryName, extent!.Value, toolCitations, sourceEvidence))
                rejection = researchEvidence is null
                    ? "retrieved citations do not corroborate the listing's locality, land type, extent and total price"
                    : "retrieved evidence does not corroborate the listing's locality, land type, extent and price";
            if (rejection is not null)
            {
                rejections.Add($"Excluded '{label}': {rejection}.");
                continue;
            }

            if (sourceEvidence is not null)
            {
                comp.SourceUrl = sourceEvidence.Url;
                comp.SourceWebsite = new Uri(sourceEvidence.Url).IdnHost;
                if (comp.TotalAskingPriceInr.HasValue)
                    comp.OriginalPriceUnit = "Total";
                if (string.IsNullOrWhiteSpace(comp.Title) || !ContainsField(comp.EvidenceExcerpt!, comp.Title))
                    comp.Title = string.IsNullOrWhiteSpace(sourceEvidence.Title) ? comp.Locality : sourceEvidence.Title;
            }
            var source = new Uri(comp.SourceUrl!);
            var id = ListingIdRegex.Match(comp.EvidenceExcerpt ?? string.Empty).Groups["id"].Value.ToUpperInvariant();
            var listing = (source.IdnHost, id);
            var fingerprint = (NormalizeDistrictToken(comp.District ?? targetLocation.District ?? "").ToUpperInvariant(),
                LocalityKey(comp.Locality), decimal.Round(extent!.Value, 2), total!.Value);
            if ((id.Length > 0 && seenListings.Contains(listing)) ||
                (fingerprints.TryGetValue(fingerprint, out var matches) &&
                 (id.Length == 0 || matches.Any(match => match.Id.Length == 0 || match.Host != listing.IdnHost))))
            {
                rejections.Add($"Excluded '{label}': duplicate listing with matching identity or locality, extent and price.");
                continue;
            }

            if (id.Length > 0)
                seenListings.Add(listing);
            if (!fingerprints.TryGetValue(fingerprint, out var identities))
                fingerprints[fingerprint] = identities = [];
            identities.Add(listing);

            var quoted = comp.QuotedUnitPriceInr;
            var mismatch = quoted is > 0 && comp.OriginalPriceUnit?.Contains("cent", StringComparison.OrdinalIgnoreCase) == true &&
                (quoted.Value > pricePerCent!.Value * 1.25m || quoted.Value < pricePerCent.Value * 0.75m);
            candidates.Add(new ValidatedComparable(comp, categoryName, extent!.Value, pricePerCent!.Value,
                geography!.Value, IsListingFresh(comp.ListingDate, referenceUtc), true, mismatch, evidenceType));
        }

        // Progress through narrower markets first. Regional rates use one coherent named market.
        List<ValidatedComparable> sample = [];
        var scope = "Insufficient";
        for (var rank = 0; rank <= 4; rank++)
        {
            var pool = rank < 4
                ? candidates.Where(c => c.GeographyRank <= rank).ToList()
                : candidates.Where(c => c.GeographyRank == 4)
                    .GroupBy(c => LocalityKey(c.Raw.Locality))
                    .OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal)
                    .FirstOrDefault()?.ToList() ?? [];
            if (pool.Count == 0)
                continue;

            var median = ComputeMedian(pool.Select(c => c.PricePerCent).Order().ToList());
            var outliers = pool.Count >= 3
                ? pool.Where(c => c.PricePerCent > median * 3m || c.PricePerCent < median / 3m).ToList()
                : [];
            foreach (var outlier in outliers)
            {
                candidates.Remove(outlier);
                pool.Remove(outlier);
                rejections.Add($"Excluded '{outlier.Raw.Title ?? outlier.Raw.Locality}': extreme price outlier in its market.");
            }
            if (pool.Count == 0 || pool.Max(c => c.PricePerCent) > pool.Min(c => c.PricePerCent) * 3m)
                continue;

            if (rank == 4 && (pool.Count < 2 || sample.Count > 0))
                continue;

            if (pool.Count > sample.Count)
            {
                sample = pool;
                scope = rank == 4 ? "BroaderMarket" : pool.All(c => c.GeographyRank == 0) ? "LocalitySpecific" : "NearbyMarket";
            }
            if (pool.Count >= 3 || rank == 4)
                break;
        }

        var prices = sample.Select(c => c.PricePerCent).Order().ToList();
        var rangeSupported = prices.Count >= 3 && scope != "BroaderMarket" && prices[0] < prices[^1];
        var fresh = sample.Count(c => c.IsFresh);
        var confidence = scope == "LocalitySpecific" && sample.Count >= 3 && fresh == sample.Count &&
            sample.All(c => !c.HasUnitPriceMismatch) ? "High"
            : scope is ("LocalitySpecific" or "NearbyMarket") && sample.Count >= 3 && fresh >= 2 &&
                sample.All(c => !c.HasUnitPriceMismatch) ? "Moderate" : "Low";
        var evidence = sample.Count > 0 ? sample : candidates;
        var evidenceTypeForResult = evidence.Count == 0 ? "Insufficient" :
            evidence.All(c => c.EvidenceType == "VerifiedTransaction") ? "VerifiedTransaction" :
            evidence.Any(c => c.EvidenceType == "VerifiedTransaction") ? "MixedVerifiedAndAsking" : "AdvertisedAskingPrice";

        var reason = scope switch
        {
            "LocalitySpecific" => $"Exact locality evidence from {sample.Count} independent listing(s), {fresh} dated within the last year.",
            "NearbyMarket" => $"Nearby-market evidence from {sample.Count} independent listing(s), {fresh} dated within the last year. Distances are unknown where only the locality relationship was established.",
            "BroaderMarket" => $"Regional reference for {sample[0].Raw.Locality} from {sample.Count} listings. Applicability to the selected locality is unverified.",
            _ => candidates.Count > 0
                ? "Comparable rates are shown individually because no coherent local, nearby or regional estimate could be supported."
                : "No individual listing could be validated for this category within the available research."
        };

        var researchScope = scope == "Insufficient" && candidates.Count > 0
            ? candidates.Min(c => c.GeographyRank) switch
            {
                0 => "LocalitySpecific",
                4 => "BroaderMarket",
                _ => "NearbyMarket"
            }
            : scope;

        return new ComparableValidationSummary(candidates, sample, candidateCount, candidateCount - candidates.Count, rejections,
            rangeSupported ? prices[prices.Count >= 4 ? prices.Count / 4 : 0] : null,
            prices.Count > 0 ? ComputeMedian(prices) : null,
            rangeSupported ? prices[prices.Count >= 4 ? prices.Count * 3 / 4 : prices.Count - 1] : null,
            confidence, researchScope, evidenceTypeForResult, reason);
    }

    private static decimal? TotalFromUnitQuote(AiNearbyComparison comp, decimal? extent)
    {
        if (comp.QuotedUnitPriceInr is not > 0 || extent is not > 0)
            return null;

        try
        {
            return comp.OriginalPriceUnit switch
            {
                "Cent" => comp.QuotedUnitPriceInr * extent,
                "Acre" => comp.QuotedUnitPriceInr * (extent / PriceConverter.CentsPerAcre),
                "SqFt" => comp.QuotedUnitPriceInr * extent * PriceConverter.SqFtPerCent,
                _ => null
            };
        }
        catch (OverflowException) { return null; }
    }

    private static bool HasCorroboratedListing(AiNearbyComparison comp, string category, decimal extent,
        IReadOnlyList<AiSourceReference> citations, LandResearchEvidence? researchEvidence)
    {
        var excerpt = comp.EvidenceExcerpt?.Trim();
        var url = researchEvidence?.Url ?? comp.SourceUrl;
        if (string.IsNullOrWhiteSpace(comp.Locality) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var source) ||
            source.Scheme is not ("http" or "https"))
            return false;

        if (researchEvidence is null)
        {
            if (citations.Count > 0 && !IsUrlVerifiedAgainstCitations(url, citations))
                return false;

            if (string.IsNullOrWhiteSpace(excerpt))
                return comp.TotalAskingPriceInr.HasValue;
        }

        if (string.IsNullOrWhiteSpace(excerpt))
            return false;

        var text = Regex.Replace(excerpt, @"\s+", " ");
        var hasOnlyUnitQuote = comp.TotalAskingPriceInr is null && comp.QuotedUnitPriceInr is > 0;
        if (hasOnlyUnitQuote && researchEvidence is null &&
            (ListingIdRegex.Matches(text).Count > 1 ||
             !ContainsField(text, comp.District) || !ContainsField(text, comp.Taluk) ||
             !citations.Any(citation => Uri.TryCreate(citation.Url, UriKind.Absolute, out var citedUrl) &&
                 source.Equals(citedUrl) &&
                 !string.IsNullOrWhiteSpace(citation.CitedText) &&
                 Regex.Replace(citation.CitedText.Trim(), @"\s+", " ").Contains(text, StringComparison.OrdinalIgnoreCase))))
            return false;
        if (researchEvidence is not null)
        {
            if ((comp.SourceUrl is not null && comp.SourceUrl != researchEvidence.Url) ||
                !Regex.Replace(researchEvidence.Text, @"\s+", " ").Contains(text, StringComparison.OrdinalIgnoreCase) ||
                ListingIdRegex.Matches(text).Count > 1 ||
                (comp.TotalAskingPriceInr.HasValue && comp.QuotedUnitPriceInr.HasValue) ||
                comp.IsVerifiedCoordinates == true || !string.IsNullOrWhiteSpace(comp.ApproximateDistance) ||
                !ContainsField(text, comp.District) || !ContainsField(text, comp.Taluk) ||
                !ContainsField(text, comp.ListingDate) ||
                (!string.IsNullOrEmpty(comp.ListingId) &&
                    !string.Equals(comp.ListingId, ReadListingId(text), StringComparison.OrdinalIgnoreCase)))
                return false;
        }

        var localityMatches = (researchEvidence is null && !hasOnlyUnitQuote) || ContainsField(text, comp.Locality);
        var forbiddenPrice = @"\b(call for price|guideline (?:value|rate|price)|circle rate|government benchmark)\b";
        if (!hasOnlyUnitQuote &&
            Regex.IsMatch(text, @"(?:\bper\s+|/\s*)(cent|acre|sq\.?\s*ft)", RegexOptions.IgnoreCase))
            return false;
        if (!localityMatches || Regex.IsMatch(text, forbiddenPrice, RegexOptions.IgnoreCase))
            return false;

        var categoryPattern = category switch
        {
            LandCategories.Residential => @"\bresidential\b|\bhouse site\b",
            LandCategories.Commercial => @"\bcommercial\b",
            LandCategories.Industrial => @"\bindustrial\s+(land|plots?)\b",
            LandCategories.AgriculturalDry => @"\bdry\s+(land|agricultural)|\bpunjai\b|புஞ்சை",
            LandCategories.AgriculturalWet => @"\bwet\s+(land|agricultural)|\bnanjai\b|நஞ்சை",
            _ => "(?!)"
        };
        var salePattern = researchEvidence is null ? @"\b(registered sale|sale deed|completed sale)\b"
            : @"\b(registered sale|registered consideration|completed sale)\b";
        if (!Regex.IsMatch(text, categoryPattern, RegexOptions.IgnoreCase) ||
            category == LandCategories.Industrial && Regex.IsMatch(text, @"\b(factory building|built.up|warehouse|industrial shed)\b", RegexOptions.IgnoreCase) ||
            comp.EvidenceType == "VerifiedTransaction" && !Regex.IsMatch(text, salePattern, RegexOptions.IgnoreCase))
            return false;

        var sourceExtents = SourceExtentRegex.Matches(text).Select(m => TryParseExtentInCents(m.Value)).Where(v => v.HasValue).ToList();
        var sourcePrices = SourcePriceRegex.Matches(text);
        if (sourceExtents.Count == 0 || sourceExtents.Any(value => Math.Abs(value!.Value - extent) > 0.01m) ||
            sourcePrices.Count == 0)
            return false;

        foreach (Match match in sourcePrices)
        {
            if (!TryParseNumber(match.Groups["amount"].Value, out var amount))
                return false;
            var scale = match.Groups["scale"].Value;
            var multiplier = scale.StartsWith("cr", StringComparison.OrdinalIgnoreCase) ? 10_000_000m : scale.Length > 0 ? 100_000m : 1m;
            if (amount > decimal.MaxValue / multiplier ||
                amount * multiplier != (hasOnlyUnitQuote ? comp.QuotedUnitPriceInr : comp.TotalAskingPriceInr))
                return false;
            if (hasOnlyUnitQuote)
            {
                var unit = Regex.Match(text[(match.Index + match.Length)..],
                    @"^\s*(?:per\s+|/\s*)(?<unit>cents?|acres?|sq\.?\s*ft\b|square feet\b)", RegexOptions.IgnoreCase).Groups["unit"].Value;
                var normalizedUnit = unit.StartsWith("cent", StringComparison.OrdinalIgnoreCase) ? "Cent"
                    : unit.StartsWith("acre", StringComparison.OrdinalIgnoreCase) ? "Acre" : unit.Length > 0 ? "SqFt" : null;
                if (normalizedUnit != comp.OriginalPriceUnit)
                    return false;
            }
        }
        return true;
    }

    private static bool ContainsField(string text, string? field) =>
        string.IsNullOrWhiteSpace(field) || Regex.IsMatch(text,
            $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(field.Trim())}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase);

    private static decimal ComputeMedian(IReadOnlyList<decimal> sorted)
    {
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] :
            decimal.Round((sorted[middle - 1] + sorted[middle]) / 2m, 2, MidpointRounding.AwayFromZero);
    }

    internal static int? GeographyRank(AiNearbyComparison comp, ResolvedLocation target)
    {
        var locality = LocalityKey(comp.Locality);
        if (locality.Length == 0)
            return null;

        var districtMatches = IsDistrictCompatible(comp.District, target.District);
        var sameRegionalMarket = districtMatches &&
            ((!string.IsNullOrWhiteSpace(comp.District) && !string.IsNullOrWhiteSpace(target.District)) ||
             (!string.IsNullOrWhiteSpace(comp.Taluk) &&
              string.Equals(comp.Taluk.Trim(), target.Taluk?.Trim(), StringComparison.OrdinalIgnoreCase)));
        if (comp.IsVerifiedCoordinates == true && DistanceKmRegex.Match(comp.ApproximateDistance ?? "") is { Success: true } match &&
            TryParseNumber(match.Groups["km"].Value, out var km))
        {
            if (km <= 1 && districtMatches && locality == LocalityKey(target.Locality)) return 0;
            if (km <= 3) return 1;
            if (km <= 5) return 2;
            if (km <= 10) return 3;
            return sameRegionalMarket ? 4 : null;
        }

        if (districtMatches && locality == LocalityKey(target.Locality)) return 0;
        if (target.NearbyLocalities.Any(n => LocalityKey(n) == locality)) return 2;
        var town = LocalityKey(target.TownOrMunicipality);
        if (districtMatches && town.Length > 0 &&
            (locality == town || comp.Locality!.Split(',').Skip(1).Any(part => LocalityKey(part) == town)))
            return 3;
        return sameRegionalMarket ? 4 : null;
    }

    private static string LocalityKey(string? name) =>
        name?.Split(',')[0].Trim().ToUpperInvariant() ?? "";

    private static bool IsListingFresh(string? listingDate, DateTime referenceUtc)
    {
        return DateOnly.TryParseExact(listingDate?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
            date >= DateOnly.FromDateTime(referenceUtc.AddMonths(-12)) && date <= DateOnly.FromDateTime(referenceUtc);
    }

    private static string NormalizeDistrictToken(string value)
    {
        return value
            .Replace("District", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("Dt", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Trim();
    }

    private static string NormalizeUrlKey(Uri uri)
    {
        return $"{uri.Host.ToLowerInvariant()}{uri.AbsolutePath.TrimEnd('/').ToLowerInvariant()}";
    }
}
