using System.Text.Json;
using Greenart.Api.Configuration;
using Greenart.Api.Models;

namespace Greenart.Api.Services.Research;

internal static class LandSourceCommand
{
    internal static async Task<bool> TryRunAsync(string[] args, IServiceProvider services, CancellationToken cancellationToken)
    {
        var preflight = args.Contains("--land-source-preflight", StringComparer.Ordinal);
        var discovery = args.Contains("--discover-erode-land-sources", StringComparer.Ordinal);
        if (!preflight && !discovery)
            return false;

        var options = services.GetRequiredService<LandResearchOptions>();
        var registry = new LandSourceRegistry(options);

        if (preflight)
        {
            Write(new
            {
                options.Provider,
                candidates = options.Tavily.DiscoverySourceHosts.Select(host => new
                {
                    host,
                    status = options.SourcePermissions.FirstOrDefault(rule =>
                        rule.ScopedPath is null && rule.Host.Equals(host, StringComparison.OrdinalIgnoreCase))?.Status.ToString()
                        ?? nameof(LandSourceStatus.PermissionNotVerified)
                }),
                discoveryHosts = registry.DiscoveryHosts(),
                approvedValuationHosts = registry.ValuationHosts(),
                licensedContext = registry.ContextSources().Select(rule => new { rule.Host, rule.ScopedPath, rule.Attribution }),
                discoveryError = options.ValidateDiscovery(),
                valuationResearchError = options.ValidateValuationResearch()
            });
            return true;
        }

        if (!args.Contains("--confirm-authorized-discovery", StringComparer.Ordinal))
        {
            Console.Error.WriteLine("Discovery requires separate authorization and --confirm-authorized-discovery.");
            Environment.ExitCode = 2;
            return true;
        }

        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider.GetRequiredService<ILandResearchProvider>();
        var results = await provider.DiscoverAsync(new ResolvedLocation
        {
            Locality = "Sanisanthai",
            TownOrMunicipality = "Erode",
            Taluk = "Erode",
            District = "Erode",
            State = "Tamil Nadu"
        }, cancellationToken);
        Write(results);
        if (results.FailureKind != AiFailureKind.None)
            Environment.ExitCode = 1;
        return true;
    }

    private static void Write(object response) =>
        Console.WriteLine(JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
}
