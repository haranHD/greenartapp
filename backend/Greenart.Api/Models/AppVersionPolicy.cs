namespace Greenart.Api.Models;

public sealed class AppVersionPolicy
{
    public string Platform { get; set; } = "";
    public string LatestVersion { get; set; } = "";
    public string LatestBuild { get; set; } = "";
    public string MinimumBuild { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string ReleaseNotes { get; set; } = "";
    public string Mode { get; set; } = "";
    public string StoreUrl { get; set; } = "";
    public bool Enabled { get; set; }
    public DateTimeOffset EffectiveAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid UpdatedById { get; set; }
    public int Revision { get; set; }
}
