using System.Globalization;
using Greenart.Api.Services.Research;

namespace Greenart.Api.Configuration;

public enum LandSourceStatus
{
    PermissionNotVerified,
    Candidate,
    ApprovedCommercial,
    LicensedOpenData,
    Restricted
}

public sealed class LandSourcePermission
{
    public string Host { get; set; } = "";
    public LandSourceStatus Status { get; set; }
    public string? ScopedPath { get; set; }
    public bool IncludeSubpaths { get; set; }
    public string TermsUrl { get; set; } = "";
    public string PermittedUse { get; set; } = "";
    public bool AllowDiscovery { get; set; }
    public bool AllowExtraction { get; set; }
    public bool AllowThirdPartyAi { get; set; }
    public bool AllowDerivedCommercialDisplay { get; set; }
    public bool AllowDerivedValuationStorage { get; set; }
    public string Attribution { get; set; } = "";
    public string Retention { get; set; } = "";
    public string VerifiedOn { get; set; } = "";

    internal bool HasDocumentation =>
        TavilyEvidence.IsPublicSourceHost(Host) &&
        Uri.TryCreate(TermsUrl, UriKind.Absolute, out var terms) && terms.Scheme == "https" &&
        terms.UserInfo.Length == 0 && !string.IsNullOrWhiteSpace(PermittedUse) &&
        !string.IsNullOrWhiteSpace(Attribution) && !string.IsNullOrWhiteSpace(Retention) &&
        DateOnly.TryParseExact(VerifiedOn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
        date <= DateOnly.FromDateTime(DateTime.UtcNow);

    internal bool HasValidScope => ScopedPath is null ||
        (ScopedPath.StartsWith('/') && ScopedPath.Length > 1 && !ScopedPath.EndsWith('/') &&
         !ScopedPath.Contains("//", StringComparison.Ordinal) &&
         ScopedPath.Split('/').All(segment => segment is not ("." or "..")) &&
         ScopedPath.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '-' or '_' or '~'));

    internal bool Matches(Uri url) =>
        Host.Equals(url.IdnHost, StringComparison.OrdinalIgnoreCase) &&
        (ScopedPath is null ||
            (url.AbsolutePath.Equals(ScopedPath, StringComparison.Ordinal) ||
             IncludeSubpaths && url.AbsolutePath.StartsWith(ScopedPath + "/", StringComparison.Ordinal)));
}
