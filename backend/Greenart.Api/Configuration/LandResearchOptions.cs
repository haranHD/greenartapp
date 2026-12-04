namespace Greenart.Api.Configuration;

public sealed class LandResearchOptions
{
    public string Provider { get; set; } = "ClaudeNative";
    public bool IncludeNearbyAmenities { get; set; }
    public TavilyOptions Tavily { get; set; } = new();
    public LandSourcePermission[] SourcePermissions { get; set; } = [];

    public bool UsesTavily => Provider.Equals("Tavily", StringComparison.OrdinalIgnoreCase);

    public string? Validate(AiOptions ai)
    {
        if (!UsesTavily)
            return Provider.Equals("ClaudeNative", StringComparison.OrdinalIgnoreCase)
                ? null : "LAND_RESEARCH_PROVIDER must be Tavily or ClaudeNative.";

        if (ai.GetSelectedProvider() != SelectedAiProvider.Claude ||
            !ai.Anthropic.Model.Equals("claude-haiku-5-5", StringComparison.OrdinalIgnoreCase))
            return "Tavily research requires Claude Haiku 5.5.";
        if (ai.ValuationStorageEnabled)
            return "Tavily land research requires VALUATION_STORAGE_ENABLED=false.";
        return ValidateValuationResearch();
    }

    internal string? ValidateValuationResearch()
    {
        var error = ValidateTavilyTransport();
        if (error is not null)
            return error;
        var hosts = new Services.Research.LandSourceRegistry(this).ValuationHosts();
        return hosts.Count == 0 || Tavily.ApprovedSourceHosts.Any(host => !hosts.Contains(host))
            ? "TAVILY_APPROVED_SOURCE_HOSTS requires documented commercial permissions and Tavily search permission for each host."
            : null;
    }

    internal string? ValidateDiscovery()
    {
        var error = ValidateTavilyTransport();
        if (error is not null)
            return error;
        if (Tavily.DiscoverySourceHosts.Length == 0)
            return null;
        return new Services.Research.LandSourceRegistry(this).DiscoveryHosts().Count == 0
            ? "No candidate host has documented Tavily discovery permission."
            : null;
    }

    private string? ValidateTavilyTransport()
    {
        if (string.IsNullOrWhiteSpace(Tavily.ApiKey))
            return "TAVILY_API_KEY is required.";
        if (Tavily.SearchDepth != "basic" || Tavily.ExtractDepth != "basic")
            return "Tavily land research supports basic search and extraction.";
        if (Tavily.MaxSearches is < 1 or > 5 || Tavily.MaxResultsPerSearch is < 1 or > 5 ||
            Tavily.MaxExtractUrls is < 1 or > 10 || Tavily.MaxConcurrency is < 1 or > 3 ||
            Tavily.TimeoutSeconds is < 1 or > 45)
            return "Tavily request limits exceed the land research budget.";
        return null;
    }
}

public sealed class TavilyOptions
{
    public string ApiKey { get; set; } = "";
    public string[] ApprovedSourceHosts { get; set; } = [];
    public string[] DiscoverySourceHosts { get; set; } =
        ["99acres.com", "magicbricks.com", "housing.com", "realestateindia.com", "1acre.in", "sfarmsindia.com", "acre24.com"];
    public string[] ContextSourceHosts { get; set; } = ["data.gov.in", "tn.data.gov.in"];
    public int MaxSearches { get; set; } = 5;
    public string SearchDepth { get; set; } = "basic";
    public int MaxResultsPerSearch { get; set; } = 5;
    public int MaxExtractUrls { get; set; } = 10;
    public string ExtractDepth { get; set; } = "basic";
    public int MaxConcurrency { get; set; } = 3;
    public int TimeoutSeconds { get; set; } = 45;
}
