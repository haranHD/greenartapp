using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;

namespace Greenart.Api.Services.Auth;

public sealed class AppleIdentity(IConfiguration config, IMemoryCache cache, IHttpClientFactory clients)
{
    private const string Issuer = "https://appleid.apple.com";
    private readonly object gate = new();

    public string? Challenge()
    {
        if (string.IsNullOrWhiteSpace(config["APPLE_SIGN_IN_CLIENT_ID"])) return null;
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        cache.Set("apple:" + nonce, true, TimeSpan.FromMinutes(5));
        return nonce;
    }

    internal async Task<AuthService.ExternalIdentity?> ValidateAsync(string token, CancellationToken ct)
    {
        var audience = config["APPLE_SIGN_IN_CLIENT_ID"];
        if (string.IsNullOrWhiteSpace(audience) || token.Length > 8192) return null;
        try
        {
            var keys = await cache.GetOrCreateAsync("apple-signing-keys", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
                using var client = clients.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(6);
                return new JsonWebKeySet(await client.GetStringAsync(Issuer + "/auth/keys", ct)).GetSigningKeys();
            });
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var claims = handler.ValidateToken(token, new TokenValidationParameters
            {
                ValidIssuer = Issuer, ValidAudience = audience, IssuerSigningKeys = keys,
                ValidateIssuerSigningKey = true, ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ClockSkew = TimeSpan.FromSeconds(30)
            }, out _);
            var nonce = claims.FindFirst("nonce")?.Value;
            var sub = claims.FindFirst("sub")?.Value;
            var email = claims.FindFirst("email")?.Value;
            if (nonce?.Length != 64 || string.IsNullOrWhiteSpace(sub) || string.IsNullOrWhiteSpace(email) ||
                !string.Equals(claims.FindFirst("email_verified")?.Value, "true", StringComparison.OrdinalIgnoreCase) ||
                !long.TryParse(claims.FindFirst("iat")?.Value, out var issued)) return null;
            lock (gate)
            {
                if (!cache.TryGetValue("apple:" + nonce, out _)) return null;
                cache.Remove("apple:" + nonce);
            }
            return new("apple:" + sub, email.Trim().ToLowerInvariant(), null, null, issued);
        }
        catch (SecurityTokenSignatureKeyNotFoundException) { cache.Remove("apple-signing-keys"); return null; }
        catch (Exception) when (!ct.IsCancellationRequested) { return null; }
    }
}
