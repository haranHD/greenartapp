using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Greenart.Api.Services.Auth;
using Greenart.Api.Services.Memberships;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Greenart.Api.Tests;

public sealed class MobileCompatibilityTests
{
    [Fact]
    public void CatalogCannotEnableCheckout()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["PLAY_PREMIUM_PRODUCT"]="play.test", ["APPLE_PREMIUM_PRODUCT"]="apple.test"
        }).Build();
        var catalog = MembershipStores.Catalog(config);
        Assert.Equal("apple.test", catalog.Single(x => x.Provider == "ios").ProductId);
        Assert.Equal("play.test", catalog.Single(x => x.Provider == "android").ProductId);
        Assert.All(catalog, x => Assert.False(x.CheckoutAvailable));
        Assert.All(MembershipStores.Catalog(null), x => Assert.Null(x.ProductId));
    }

    [Fact]
    public async Task AppleRequiresExpectedAudienceAndSingleUseChallenge()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var rsa = RSA.Create(2048);
        var key = new RsaSecurityKey(rsa) { KeyId = "fixture" };
        cache.Set<IList<SecurityKey>>("apple-signing-keys", new List<SecurityKey> { key });
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var apple = new AppleIdentity(config, cache, null!);
        Assert.Null(apple.Challenge());
        config["APPLE_SIGN_IN_CLIENT_ID"] = "fixture.app";
        var nonce = apple.Challenge()!;
        string Sign(string audience) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            "https://appleid.apple.com", audience, new Claim[] {
                new("sub", "123"), new("nonce", nonce), new("email", "test@example.org"),
                new("email_verified", "true"), new("iat", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString())
            }, expires: DateTime.UtcNow.AddMinutes(2), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.RsaSha256)));
        Assert.Null(await apple.ValidateAsync(Sign("wrong.app"), default));
        var token = Sign("fixture.app");
        Assert.Equal("apple:123", (await apple.ValidateAsync(token, default))?.Subject);
        Assert.Null(await apple.ValidateAsync(token, default));
    }
}
