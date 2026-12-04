using Greenart.Api.Models;

namespace Greenart.Api.Services.Research;

public interface ILandResearchProvider
{
    Task<LandSourceDiscoveryResult> DiscoverAsync(ResolvedLocation location, CancellationToken cancellationToken);
    Task<LandResearchResult> ResearchAsync(ResolvedLocation location, CancellationToken cancellationToken);
}
