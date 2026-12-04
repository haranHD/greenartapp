namespace Greenart.Api.Models;

public sealed record LandResearchEvidence(
    string Id, string Url, string Title, string Text, string ResearchCategory, string SearchLocality,
    DateTimeOffset RetrievedAt, string Provenance, string? ListingId = null);

public sealed class LandResearchDiagnostics
{
    public string Provider { get; init; } = "Tavily";
    public List<string> SearchQueries { get; init; } = [];
    public int Searches { get; set; }
    public int FailedSearches { get; set; }
    public int ExtractionAttempts { get; set; }
    public int ExtractionSuccesses { get; set; }
    public int ReportedExtractionFailures { get; set; }
    public decimal SearchCredits { get; set; }
    public decimal ExtractionCredits { get; set; }
    public bool CreditsEstimated { get; set; }
    public decimal EstimatedCostUsd => (SearchCredits + ExtractionCredits) * 0.008m;
    public int EvidenceBlocks { get; set; }
    public List<string> Issues { get; } = [];
    public long ElapsedMilliseconds { get; set; }
}

public sealed record LandResearchResult(
    IReadOnlyList<LandResearchEvidence> Evidence, LandResearchDiagnostics Diagnostics, AiFailureKind FailureKind);

public sealed record LandSourceDiscoveryHit(string ResearchCategory, string Url);

public sealed record LandSourceDiscoveryResult(
    IReadOnlyList<LandSourceDiscoveryHit> Candidates, LandResearchDiagnostics Diagnostics, AiFailureKind FailureKind,
    string? ConfigurationError = null);
