using Greenart.Api.Controllers;
using Xunit;

namespace Greenart.Api.Tests;

public sealed class AppVersionPoliciesTests
{
    private static AppVersionPolicyRequest Policy => new(
        "1.2.3", "123", "120", "GreenArt update", null, null, "mandatory",
        "https://play.google.com/store/apps/details?id=group.greenart.mobile",
        true, DateTimeOffset.UnixEpoch, 0, true);

    [Fact]
    public void ValidatesAndroidLimitsAndStoreConfirmation()
    {
        Assert.Null(AppVersionPoliciesController.ValidatePolicy("android", Policy));
        Assert.NotNull(AppVersionPoliciesController.ValidatePolicy("android", Policy with { LatestBuild = "123.0" }));
        Assert.NotNull(AppVersionPoliciesController.ValidatePolicy("android", Policy with { LatestBuild = "2100000001" }));
        Assert.NotNull(AppVersionPoliciesController.ValidatePolicy("android", Policy with { ReleaseAvailable = false }));
        Assert.Null(AppVersionPoliciesController.ValidatePolicy("android", Policy with { Enabled = false, ReleaseAvailable = false }));
    }

    [Fact]
    public void ValidatesIosBuildSegmentsAndStoreHost()
    {
        var policy = Policy with
        {
            LatestBuild = "12.10.1",
            MinimumBuild = "12.9.20",
            StoreUrl = "https://apps.apple.com/in/app/greenart/id123456"
        };
        Assert.Null(AppVersionPoliciesController.ValidatePolicy("ios", policy));
        Assert.NotNull(AppVersionPoliciesController.ValidatePolicy("ios", policy with { MinimumBuild = "12.10.2" }));
        Assert.NotNull(AppVersionPoliciesController.ValidatePolicy("ios", policy with { StoreUrl = policy.StoreUrl + "?next=1" }));
        Assert.NotNull(AppVersionPoliciesController.ValidatePolicy("ios", policy with { StoreUrl = "https://apps.apple.com.example.test/app/id123456" }));
    }
}
