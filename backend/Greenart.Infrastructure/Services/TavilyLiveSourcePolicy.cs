using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;

namespace Greenart.Infrastructure.Services;

public sealed record TavilySourceOperations(bool? Search, bool Process, bool Display, bool Extract)
{
    public bool CanAnalyze => Search != false && Process && Display;
}

internal sealed record AreaSourceAttribution(string Label, string? LicenseUrl = null);

public sealed class TavilyLiveSourcePolicy(IConfiguration config)
{
    public TavilyLiveSourceRules Read() => new(config.GetSection("AreaValuation:TavilySources").GetChildren());
}

public sealed class TavilyLiveSourceRules
{
    private sealed record Rule(Uri Scope, bool Descendants, bool Subdomains,
        bool? Search, bool? Process, bool? Display, bool? Extract)
    {
        public bool DeniesHost => Search == false && Descendants && Scope.AbsolutePath == "/";

        public bool CoversHost(string host) => host.Equals(Scope.IdnHost, StringComparison.OrdinalIgnoreCase) ||
            Subdomains && host.EndsWith("." + Scope.IdnHost, StringComparison.OrdinalIgnoreCase);

        public bool Covers(Uri page) => CoversHost(page.IdnHost) && (Scope.AbsolutePath == page.AbsolutePath ||
            Descendants && page.AbsolutePath.StartsWith(Scope.AbsolutePath.TrimEnd('/') + "/", StringComparison.Ordinal));
    }
    private readonly Rule[] rules;

    internal TavilyLiveSourceRules(IEnumerable<IConfigurationSection> sections)
    {
        rules = sections.Select(s =>
        {
            var url = s["Url"]?.Trim();
            var domain = s["Domain"]?.Trim();
            var domainRule = !string.IsNullOrEmpty(domain);
            if (string.IsNullOrWhiteSpace(s["TermsReference"]) ||
                (domainRule && (!string.IsNullOrEmpty(url) || Uri.CheckHostName(domain) != UriHostNameType.Dns))) return null;
            var scope = domainRule ? $"https://{domain}/" : url;
            if (string.IsNullOrEmpty(scope) || !TavilyMarketPilot.SafePilotUrl(scope)) return null;
            bool? Decision(string key) => s[key] is { } value ? bool.TryParse(value, out var allowed) && allowed : null;
            return new Rule(new Uri(scope), domainRule || Decision("IncludeDescendants") == true,
                domainRule && Decision("IncludeSubdomains") == true, Decision("SearchAuthorized"),
                Decision("ProcessingAuthorized"), Decision("DerivedDisplayAuthorized"), Decision("ExtractionAuthorized"));
        }).OfType<Rule>().ToArray();
    }

    public string[] SearchDomains => rules.Where(r => r.Search == true)
        .Select(r => r.Scope.IdnHost).Distinct(StringComparer.OrdinalIgnoreCase).Take(300).ToArray();

    public string[] ExcludedSearchDomains => rules.Where(r => r.DeniesHost)
        .Select(r => r.Scope.IdnHost).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    internal bool AllowsSearchHost(string host, IReadOnlyList<string> includedDomains) =>
        !rules.Any(r => r.DeniesHost && r.CoversHost(host)) && (includedDomains.Count == 0 ||
            rules.Any(r => r.Search == true && includedDomains.Contains(r.Scope.IdnHost, StringComparer.OrdinalIgnoreCase) && r.CoversHost(host)));

    public TavilySourceOperations Match(string url)
    {
        var normalized = GetListingUrl(url);
        if (normalized == null) return new(false, false, false, false);
        var decisions = Decisions(new Uri(normalized));
        return new(decisions.Search, decisions.Process == true, decisions.Display == true, decisions.Extract == true);
    }

    internal AreaSourceAttribution? GetAggregateAttribution(TavilyHit hit)
    {
        var normalized = GetListingUrl(hit.Url);
        if (normalized == null) return null;
        var page = new Uri(normalized);
        var decisions = Decisions(page);
        if (decisions.Search == false || decisions.Process == false || decisions.Display == false) return null;

        // Published open data terms apply without a configured grant.
        if (page.IdnHost is "data.gov.in" or "www.data.gov.in" or "tn.data.gov.in" &&
            page.AbsolutePath.StartsWith("/resource/", StringComparison.Ordinal)) return PublishedOpenDataAttribution(hit);

        // A documented publisher agreement can also establish permission for its scope.
        return decisions.Process == true && decisions.Display == true ? new(page.IdnHost) : null;
    }

    private static AreaSourceAttribution? PublishedOpenDataAttribution(TavilyHit hit)
    {
        if (string.IsNullOrWhiteSpace(hit.Title) || hit.Title.Length > 250 ||
            !Regex.IsMatch(hit.Content, @"Government Open Data Licen[cs]e(?:\s*[-–]\s*|\s+)India", RegexOptions.IgnoreCase) ||
            Regex.IsMatch(hit.Content, @"\b(?:sandbox|demonstration purposes|restricted|personal information|third.party content)\b", RegexOptions.IgnoreCase)) return null;

        var department = Regex.Match(hit.Content, @"(?:Ministry\s*/\s*State\s*/\s*Department|Data Provider)\s*:\s*(?<value>[^\r\n|]{3,140})(?=[\r\n|]|$)", RegexOptions.IgnoreCase);
        var published = Regex.Match(hit.Content, @"(?:Published on|Publication date|Published date)\s*:\s*(?<value>\d{1,2}[/.-]\d{1,2}[/.-]\d{4}|\d{4}-\d{2}-\d{2})", RegexOptions.IgnoreCase);
        if (!department.Success || !published.Success ||
            !DateOnly.TryParse(published.Groups["value"].Value, CultureInfo.GetCultureInfo("en-IN"), DateTimeStyles.None, out var date)) return null;

        const string license = "https://www.meity.gov.in/static/uploads/2024/02/Gazette-Notification_OpenDataLicense_13.02.2017.pdf";
        var title = hit.Title.Split('|', 2)[0].Trim();
        if (title.Length == 0) return null;
        var provider = department.Groups["value"].Value.Trim();
        return new($"{provider}, {date.Year}, {title}, Open Government Data Platform India, {date:dd'/'MM}. Government Open Data License – India", license);
    }

    private (bool? Search, bool? Process, bool? Display, bool? Extract) Decisions(Uri page)
    {
        var matches = rules.Where(r => r.Covers(page)).ToArray();
        bool? Decision(Func<Rule, bool?> read) => matches.Any(r => read(r) == false) ? false :
            matches.Any(r => read(r) == true) ? true : null;
        return (Decision(r => r.Search), Decision(r => r.Process), Decision(r => r.Display), Decision(r => r.Extract));
    }

    internal static string? GetListingUrl(string url)
    {
        if (!SafeMarketEvidenceRetriever.IsPublicUrl(url) || !Uri.TryCreate(url, UriKind.Absolute, out var page) ||
            page.Fragment.Length != 0) return null;
        if (page.AbsolutePath.Contains("%2f", StringComparison.OrdinalIgnoreCase) ||
            page.AbsolutePath.Contains("%5c", StringComparison.OrdinalIgnoreCase) ||
            page.AbsolutePath.Contains("%25", StringComparison.OrdinalIgnoreCase)) return null;
        if (page.Query.Length == 0) return url;
        var keys = page.Query[1..].Split('&').Select(part => part.Split('=', 2)[0].ToLowerInvariant());
        return keys.All(key => key is "utm_source" or "utm_medium" or "utm_campaign" or "utm_term" or
            "utm_content" or "utm_id" or "gclid" or "fbclid" or "msclkid") ? page.GetLeftPart(UriPartial.Path) : null;
    }
}
