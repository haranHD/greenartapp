using System.Text.RegularExpressions;
using Greenart.Api.Models;

namespace Greenart.Api.Services.Research;

internal static class TavilyEvidence
{
    private static readonly Regex Extent = new(@"\b\d[\d.,]*\s*(?:acres?|cents?|sq\.?\s*ft\b|square feet\b)", RegexOptions.IgnoreCase);
    private static readonly Regex Price = new(@"(?:₹|\bINR|\bRs\.?)\s*\d|\b\d[\d.,]*\s*(?:crores?|cr\b|lakhs?|lacs?)\b", RegexOptions.IgnoreCase);
    private static readonly Regex Property = new(@"\b(?:land|plots?|farm|punjai|nanjai|sale deed|house site)\b|நிலம்|புஞ்சை|நஞ்சை", RegexOptions.IgnoreCase);
    private static readonly Regex Unrelated = new(
        @"ignore (?:all |any |the )?(?:previous|prior|above)|system prompt|developer message|call for price|guideline value|cookie policy|privacy policy|all rights reserved|sign in|sign up|contact us|advertisement",
        RegexOptions.IgnoreCase);
    private static readonly Regex Contact = new(
        @"\b[\w.+-]+@[\w.-]+\.[a-z]{2,}\b|(?:\+91[\s().-]*|\b(?:mobile|phone|whatsapp|call)\s*[:.-]?\s*)(?:\d[\s().-]*){10}|(?<![\d,])[6-9]\d{9}(?![\d,])",
        RegexOptions.IgnoreCase);

    internal static bool IsPublicSourceHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host) || Uri.CheckHostName(host) != UriHostNameType.Dns ||
            !host.Contains('.') || host.EndsWith('.') || host.Any(c => c > 127))
            return false;
        var suffix = host.Split('.')[^1].ToLowerInvariant();
        return suffix is not ("local" or "localhost" or "internal" or "lan" or "home" or "test" or "invalid" or "example" or "onion" or "arpa");
    }

    internal static string? ApprovedUrl(string? value, IReadOnlySet<string> approvedHosts)
    {
        if (value is null || value.Length > 2048 || value.Contains('\\') || value.Any(char.IsControl) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            uri.UserInfo.Length != 0 || !uri.IsDefaultPort || !IsPublicSourceHost(uri.IdnHost) ||
            !approvedHosts.Contains(uri.IdnHost) ||
            Regex.IsMatch(Uri.UnescapeDataString(uri.Query),
                @"(?:[?&])(?:access_token|auth|authorization|token|key|api_key|secret|sig|session|password|email|phone|next|redirect|url)=", RegexOptions.IgnoreCase))
            return null;

        return new UriBuilder(uri) { Fragment = "" }.Uri.AbsoluteUri;
    }

    internal static string? CleanPlace(string? place)
    {
        if (string.IsNullOrWhiteSpace(place) || place.Length > 80 ||
            !Regex.IsMatch(place, @"^[\p{L}\p{M}\p{N}\s.'()-]+$") || place.Any(char.IsControl) ||
            place.Count(char.IsDigit) > 4 ||
            place.Equals("unknown", StringComparison.OrdinalIgnoreCase) ||
            Contact.IsMatch(place))
            return null;
        return place.Trim();
    }

    internal static bool HasExtent(string text) => Extent.IsMatch(text);
    internal static bool HasPrice(string text) => Price.IsMatch(text);
    internal static bool LooksLikeProperty(string text) => Property.IsMatch(text);
    internal static bool MatchesCategory(string text, string category) =>
        Regex.IsMatch(text, category switch
        {
            LandCategories.Residential => @"\bresidential\b|\bhouse site\b",
            LandCategories.Commercial => @"\bcommercial\b",
            LandCategories.Industrial => @"\bindustrial\b",
            LandCategories.AgriculturalDry => @"\b(dry|punjai|rainfed)\b|புஞ்சை",
            LandCategories.AgriculturalWet => @"\b(wet|nanjai)\b|நஞ்சை",
            _ => "(?!)"
        }, RegexOptions.IgnoreCase);

    internal static string CleanTitle(string? title) => Contact.Replace(title ?? "", "").Trim();

    internal static IEnumerable<string> ListingBlocks(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            yield break;

        foreach (var chunk in Regex.Split(text, @"\s*\[\.\.\.\]\s*|\r?\n[\t ]*\r?\n"))
        {
            // Break at discarded lines so facts from opposite sides never become one excerpt.
            var lines = new List<string>();
            foreach (var line in chunk.Split('\n').Append(""))
            {
                if (!string.IsNullOrWhiteSpace(line) && !Unrelated.IsMatch(line))
                {
                    lines.Add(Contact.Replace(line, " ").Trim());
                    continue;
                }
                var block = Regex.Replace(string.Join(' ', lines), @"\s+", " ").Trim();
                lines.Clear();
                if (block.Length is > 0 and <= 3200 && LooksLikeProperty(block) && HasExtent(block) && HasPrice(block))
                    yield return block;
            }
        }
    }
}
