using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed partial class AppVersionPoliciesController(GreenartDbContext db, TimeProvider clock) : ControllerBase
{
    [HttpGet("app-versions/{platform}")]
    [AllowAnonymous]
    public async Task<IActionResult> Current(string platform, CancellationToken ct)
    {
        if (!IsPlatform(platform)) return NotFound();
        var now = clock.GetUtcNow();
        var policy = await db.AppVersionPolicies.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Platform == platform && row.Enabled && row.EffectiveAt <= now, ct);
        return Ok(new CurrentAppVersionPolicyResponse(policy is null ? null : ToResponse(policy)));
    }

    [HttpGet("admin/app-versions")]
    [Authorize(Policy = "AdministratorPolicy")]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var rows = await db.AppVersionPolicies.AsNoTracking().OrderBy(row => row.Platform).ToListAsync(ct);
        return Ok(new { items = rows.Select(ToResponse) });
    }

    [HttpPut("admin/app-versions/{platform}")]
    [Authorize(Policy = "AdministratorPolicy")]
    public async Task<IActionResult> Save(string platform, AppVersionPolicyRequest request, CancellationToken ct)
    {
        if (!IsPlatform(platform)) return NotFound();
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var adminId))
            return Unauthorized();

        if (ValidatePolicy(platform, request) is { } error) return BadRequest(new { error });

        var row = await db.AppVersionPolicies.SingleOrDefaultAsync(item => item.Platform == platform, ct);
        if ((row?.Revision ?? 0) != request.Revision) return RevisionConflict();
        if (row is null)
        {
            row = new AppVersionPolicy { Platform = platform };
            db.AppVersionPolicies.Add(row);
        }

        row.LatestVersion = request.LatestVersion.Trim();
        row.LatestBuild = request.LatestBuild.Trim();
        row.MinimumBuild = request.MinimumBuild.Trim();
        row.Title = request.Title.Trim();
        row.Description = request.Description?.Trim() ?? "";
        row.ReleaseNotes = request.ReleaseNotes?.Trim() ?? "";
        row.Mode = request.Mode;
        row.StoreUrl = request.StoreUrl.Trim();
        row.Enabled = request.Enabled;
        row.EffectiveAt = request.EffectiveAt!.Value.ToUniversalTime();
        row.UpdatedAt = clock.GetUtcNow();
        row.UpdatedById = adminId;
        row.Revision += 1;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return RevisionConflict();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return RevisionConflict();
        }

        return Ok(ToResponse(row));
    }

    private IActionResult RevisionConflict() => Conflict(new { error = "This update policy changed. Reload it before saving." });

    private static bool IsPlatform(string platform) => platform is "android" or "ios";

    internal static string? ValidatePolicy(string platform, AppVersionPolicyRequest request)
    {
        if (!VersionPattern().IsMatch(request.LatestVersion.Trim()))
            return "Enter an app version such as 1.2.3.";
        if (request.Mode is not ("optional" or "mandatory"))
            return "Choose an optional or mandatory update.";
        if (!TryParseBuild(platform, request.LatestBuild, out var latest) ||
            !TryParseBuild(platform, request.MinimumBuild, out var minimum))
            return platform == "android" ? "Android builds must be integers from 1 to 2100000000."
                : "Use an iOS build such as 12 or 12.3.1, starting with a positive integer.";
        if (minimum.CompareTo(latest) > 0) return "Minimum supported build must be at or below the latest released build.";
        if (!IsStoreUrl(platform, request.StoreUrl)) return "Enter the official store listing URL for this platform.";
        if (request.EffectiveAt is null) return "Supply the date and time this policy takes effect.";
        if (request.Enabled && !request.ReleaseAvailable) return "Confirm the release is available in the store before enabling the policy.";
        return null;
    }

    internal static bool TryParseBuild(string platform, string raw, out (int Major, int Minor, int Patch) build)
    {
        build = default;
        var parts = raw.Trim().Split('.');
        if (platform == "android" ? parts.Length != 1 : parts.Length is < 1 or > 3) return false;
        var numbers = new int[3];
        for (var index = 0; index < parts.Length; index++)
            if (!int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]) ||
                numbers[index] > 2_100_000_000) return false;
        build = (numbers[0], numbers[1], numbers[2]);
        return numbers[0] > 0;
    }

    internal static bool IsStoreUrl(string platform, string raw)
    {
        var value = raw.Trim();
        if (platform == "android")
            return value == "https://play.google.com/store/apps/details?id=group.greenart.mobile";
        return platform == "ios" && value.StartsWith("https://apps.apple.com/", StringComparison.Ordinal) &&
            AppStorePath().IsMatch(value["https://apps.apple.com".Length..]);
    }

    private static AppVersionPolicyResponse ToResponse(AppVersionPolicy row) =>
        new(row.Platform, row.LatestVersion, row.LatestBuild, row.MinimumBuild, row.Title, row.Description,
            row.ReleaseNotes, row.Mode, row.StoreUrl, row.Enabled, row.EffectiveAt, row.UpdatedAt, row.Revision);

    [GeneratedRegex(@"^[0-9]+\.[0-9]+\.[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"^/(?:[a-z]{2}/)?app/(?:[a-zA-Z0-9%_-]+/)?id[1-9][0-9]*/?$", RegexOptions.CultureInvariant)]
    private static partial Regex AppStorePath();
}

public sealed record AppVersionPolicyRequest(
    [Required, StringLength(24)] string LatestVersion,
    [Required, StringLength(32)] string LatestBuild,
    [Required, StringLength(32)] string MinimumBuild,
    [Required, StringLength(120)] string Title,
    [StringLength(1000)] string? Description,
    [StringLength(4000)] string? ReleaseNotes,
    [Required, StringLength(9)] string Mode,
    [Required, StringLength(400)] string StoreUrl,
    bool Enabled,
    DateTimeOffset? EffectiveAt,
    [Range(0, int.MaxValue - 1)] int Revision,
    bool ReleaseAvailable);

public sealed record AppVersionPolicyResponse(
    string Platform, string LatestVersion, string LatestBuild, string MinimumBuild, string Title,
    string Description, string ReleaseNotes, string Mode, string StoreUrl, bool Enabled,
    DateTimeOffset EffectiveAt, DateTimeOffset UpdatedAt, int Revision);

public sealed record CurrentAppVersionPolicyResponse(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] AppVersionPolicyResponse? Policy);
