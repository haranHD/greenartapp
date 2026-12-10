using Greenart.Api.Configuration;

namespace Greenart.Api.Services.Research;

internal sealed class LandSourceRegistry(LandResearchOptions options)
{
    internal IReadOnlySet<string> DiscoveryHosts() => options.Tavily.DiscoverySourceHosts
        .Where(host => !IsContextHost(host) && CanSearchHost(host)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal IReadOnlySet<string> ValuationHosts() => options.Tavily.ApprovedSourceHosts
        .Where(host => !IsContextHost(host) && CanSearchHost(host) && HasCommercialScope(host))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal bool AllowsDerivedValuationStorage()
    {
        var hosts = ValuationHosts();
        return hosts.Count > 0 && options.Tavily.ApprovedSourceHosts.All(host => hosts.Contains(host)) &&
               options.SourcePermissions
                   .Where(rule => hosts.Contains(rule.Host) && IsCommercial(rule))
                   .Concat(ContextSources())
                   .All(rule => rule.AllowDerivedValuationStorage);
    }

    internal LandSourcePermission? StorageAttribution(string source)
    {
        var verified = ValuationUrl(source, ValuationHosts());
        return verified is not null && Match(new Uri(verified)) is { AllowDerivedValuationStorage: true } rule
            ? rule : null;
    }

    internal IReadOnlySet<string> ExcludedDiscoveryHosts() => options.SourcePermissions
        .Where(rule => rule.Status is LandSourceStatus.Restricted or LandSourceStatus.PermissionNotVerified)
        .Select(rule => rule.Host)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal string? DiscoveryUrl(string? supplied, IReadOnlySet<string> hosts)
    {
        if (hosts.Count == 0)
        {
            if (!Uri.TryCreate(supplied, UriKind.Absolute, out var generalUri))
                return null;
            var hostSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { generalUri.IdnHost };
            var generalUrl = TavilyEvidence.ApprovedUrl(supplied, hostSet);
            if (generalUrl is null)
                return null;
            var excluded = ExcludedDiscoveryHosts();
            return excluded.Contains(generalUri.IdnHost) || IsContextHost(generalUri.IdnHost)
                ? null
                : generalUri.GetLeftPart(UriPartial.Path);
        }

        var url = TavilyEvidence.ApprovedUrl(supplied, hosts);
        if (url is null)
            return null;

        var uri = new Uri(url);
        var rule = Match(uri);
        // Return only the URL path. Do not print URL queries or page text in discovery.
        return rule is { HasDocumentation: true, AllowDiscovery: true, Status: LandSourceStatus.Candidate or LandSourceStatus.ApprovedCommercial } &&
               IsRequestWithinScope(uri, rule) ? uri.GetLeftPart(UriPartial.Path) : null;
    }

    internal string? ValuationUrl(string? supplied, IReadOnlySet<string> hosts)
    {
        var url = TavilyEvidence.ApprovedUrl(supplied, hosts);
        if (url is null)
            return null;

        var uri = new Uri(url);
        return !IsContextHost(uri.IdnHost) && Match(uri) is { } rule && IsCommercial(rule) &&
               IsRequestWithinScope(uri, rule) ? url : null;
    }

    internal IReadOnlyList<LandSourcePermission> ContextSources() => options.SourcePermissions.Where(rule =>
        rule.Status == LandSourceStatus.LicensedOpenData && rule.ScopedPath is not null &&
        ContextPermission($"https://{rule.Host}{rule.ScopedPath}") == rule).ToList();

    internal LandSourcePermission? ContextPermission(string? supplied)
    {
        var contextHosts = options.Tavily.ContextSourceHosts.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var url = TavilyEvidence.ApprovedUrl(supplied, contextHosts);
        if (url is null)
            return null;

        var uri = new Uri(url);
        var rule = Match(uri);
        return rule is { Status: LandSourceStatus.LicensedOpenData, ScopedPath: not null, HasDocumentation: true } &&
               IsRequestWithinScope(uri, rule) ? rule : null;
    }

    private bool IsContextHost(string host) => options.Tavily.ContextSourceHosts.Contains(host, StringComparer.OrdinalIgnoreCase);

    private bool CanSearchHost(string host)
    {
        var rules = options.SourcePermissions.Where(rule =>
            rule.ScopedPath is null && string.Equals(rule.Host, host, StringComparison.OrdinalIgnoreCase)).ToArray();
        return rules.Length == 1 && rules[0] is
        {
            HasDocumentation: true, AllowDiscovery: true, Status: LandSourceStatus.Candidate or LandSourceStatus.ApprovedCommercial
        };
    }

    private bool HasCommercialScope(string host) => options.SourcePermissions.Any(rule =>
        rule.Host.Equals(host, StringComparison.OrdinalIgnoreCase) && IsCommercial(rule) &&
        Match(new Uri($"https://{host}{rule.ScopedPath ?? "/"}")) == rule);

    private LandSourcePermission? Match(Uri uri)
    {
        var hostRules = options.SourcePermissions.Where(rule =>
            rule.Host.Equals(uri.IdnHost, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (hostRules.Any(rule => !rule.HasValidScope) ||
            (uri.AbsolutePath.Contains('%') && hostRules.Any(rule => rule.ScopedPath is not null)))
            return null;
        var matches = hostRules.Where(rule => rule.Matches(uri))
            .OrderByDescending(rule => rule.ScopedPath?.Length ?? 0).ToArray();
        // Conflicting permissions at the same scope fail closed.
        return matches.Length > 0 && (matches.Length == 1 || matches[0].ScopedPath?.Length != matches[1].ScopedPath?.Length)
            ? matches[0] : null;
    }

    private static bool IsRequestWithinScope(Uri uri, LandSourcePermission rule) =>
        rule.ScopedPath is null || (uri.Scheme == "https" && uri.Query.Length == 0);

    private static bool IsCommercial(LandSourcePermission rule) =>
        rule is
        {
            Status: LandSourceStatus.ApprovedCommercial, HasDocumentation: true, HasValidScope: true,
            AllowDiscovery: true, AllowExtraction: true, AllowThirdPartyAi: true, AllowDerivedCommercialDisplay: true
        };
}
