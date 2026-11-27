using System.Text.Json;
using Greenart.Application.Common.Interfaces;
using Greenart.Domain.Enums;
using Greenart.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

var pin = new PilotLocation(11.4471, 77.6840, "Bhavani", "Bhavani", "Erode", "Tamil Nadu");
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
var stage = args.FirstOrDefault();
var category = LandUsageType.Residential;
if (args.Skip(1).FirstOrDefault(x => x.StartsWith("--category=", StringComparison.Ordinal)) is { } option &&
    (!Enum.TryParse(option["--category=".Length..], true, out category) || category is not
        (LandUsageType.Residential or LandUsageType.Commercial or LandUsageType.AgriculturalDry or LandUsageType.AgriculturalWet or LandUsageType.Industrial)))
{
    Console.Error.WriteLine("Unsupported category.");
    return 2;
}
if (stage is not ("search" or "gemini" or "combined" or "live") || !args.Contains("--allow-billable"))
{
    Console.WriteLine("Usage: search|gemini|combined|live --allow-billable [--category=Residential] [--rights=path.json]");
    return 2;
}
if (stage == "live" && category != LandUsageType.Residential)
{
    Console.Error.WriteLine("The live pilot currently accepts Residential only.");
    return 2;
}

var settingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "TAVILY_API_KEY", "Tavily:MaxResults", "Tavily:TimeoutSeconds", "GEMINI_API_KEY", "GEMINI_MODEL",
    "PRICE_RESEARCH_GEMINI_MODEL", "PriceResearch:Gemini:ApiKey", "PriceResearch:Gemini:Model",
    "PRICE_RESEARCH_ENABLED", "MARKET_RESEARCH_SOURCE_MODE"
};
var local = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
if (File.Exists(".env"))
    foreach (var line in File.ReadLines(".env"))
    {
        var parts = line.Split('=', 2);
        var key = parts[0].Trim().Replace("__", ":");
        if (parts.Length == 2 && (settingNames.Contains(key) ||
            key.StartsWith("AreaValuation:TavilySources:", StringComparison.OrdinalIgnoreCase)))
            local[key] = parts[1].Trim().Trim('"', '\'');
    }
var config = new ConfigurationBuilder().AddInMemoryCollection(local).AddEnvironmentVariables().Build();
var services = new ServiceCollection().AddSingleton<IConfiguration>(config);
services.AddHttpClient<TavilySearchService>().ConfigurePrimaryHttpMessageHandler(NoRedirects).RemoveAllLoggers();
services.AddSingleton<PilotGeminiDiagnostics>();
services.AddTransient<PilotGeminiErrorHandler>();
var geminiClient = services.AddHttpClient<LandMarketResearchService>()
    .ConfigurePrimaryHttpMessageHandler(NoRedirects).RemoveAllLoggers();
if (stage != "live") geminiClient.AddHttpMessageHandler<PilotGeminiErrorHandler>();
services.AddHttpClient("pilot-source").ConfigurePrimaryHttpMessageHandler(SafeMarketEvidenceRetriever.CreateHandler).RemoveAllLoggers();
services.AddTransient<IMarketEvidenceRetriever>(sp => new SafeMarketEvidenceRetriever(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("pilot-source"), followRedirects: false));
services.AddTransient<TavilyMarketPilot>();
services.AddSingleton<TavilyLiveSourcePolicy>();
using var provider = services.BuildServiceProvider();
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(110));
Console.CancelKeyPress += (_, e) => { e.Cancel = true; deadline.Cancel(); };

try
{
    switch (stage)
    {
        case "search":
            var search = await provider.GetRequiredService<TavilySearchService>()
                .SearchAsync(TavilyMarketPilot.Query(pin, category), null, deadline.Token);
            Print(new { category = category.ToString(), search.Status, search.HttpStatus, search.Elapsed,
                search.Credits, search.RetryAfter, Results = search.Hits.Count,
                DiscoveryUrls = search.Hits.Select(x => x.Url).Where(TavilyMarketPilot.SafePilotUrl).Distinct() });
            return search.Status == "Success" ? 0 : 1;
        case "gemini":
            var probe = await provider.GetRequiredService<LandMarketResearchService>().ProbePilotAsync(deadline.Token);
            var diagnostics = provider.GetRequiredService<PilotGeminiDiagnostics>();
            Print(new { Probe = probe, CredentialLoaded = diagnostics.CredentialLoaded, ProviderError = diagnostics.Error });
            return probe.Status == "Success" ? 0 : 1;
        case "live":
            var live = await provider.GetRequiredService<TavilyMarketPilot>().SearchAreaAsync(pin, [category],
                provider.GetRequiredService<TavilyLiveSourcePolicy>().Read(), deadline.Token);
            Print(new { category = category.ToString(), result = live });
            return live.Status == "Available" ? 0 : 1;
        default:
            var rightsPath = args.FirstOrDefault(x => x.StartsWith("--rights=", StringComparison.Ordinal))?["--rights=".Length..];
            var grants = rightsPath == null ? null : JsonSerializer.Deserialize<PilotSourceGrant[]>(await File.ReadAllTextAsync(rightsPath, deadline.Token), json);
            if (grants == null || !grants.Any(g => g != null && TavilyMarketPilot.UsableGrant(g)))
            {
                Console.Error.WriteLine("Combined research requires explicit page-level extraction, AI processing and display grants.");
                return 2;
            }
            if (!provider.GetRequiredService<LandMarketResearchService>().IsConfigured)
            {
                Console.Error.WriteLine("Gemini authorized-source configuration is unavailable.");
                return 2;
            }
            var result = await provider.GetRequiredService<TavilyMarketPilot>().RunAsync(pin, category, grants, deadline.Token);
            Print(new { category = category.ToString(), Result = result });
            return result.Extract.Status == "Success" && result.Gemini?.Status == "Success" ? 0 : 1;
    }
}
catch (OperationCanceledException) { Console.Error.WriteLine("Pilot cancelled or exceeded its overall deadline."); return 1; }
catch (Exception e) when (e is IOException or JsonException or ArgumentException)
{
    Console.Error.WriteLine("Pilot configuration or input could not be read.");
    return 2;
}

void Print(object data) => Console.WriteLine(JsonSerializer.Serialize(data, json));
static HttpMessageHandler NoRedirects() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false };
