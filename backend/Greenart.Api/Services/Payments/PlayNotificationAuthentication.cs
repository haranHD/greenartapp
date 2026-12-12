using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Greenart.Api.Services.Payments;

public sealed class PlayNotificationAuthentication(IConfiguration configuration)
{
    private readonly ConfigurationManager<OpenIdConnectConfiguration> metadata = new(
        "https://accounts.google.com/.well-known/openid-configuration", new OpenIdConnectConfigurationRetriever());

    public async Task<bool> IsAuthenticatedAsync(string authorization, CancellationToken ct)
    {
        var audience = configuration["PLAY_RTDN_AUDIENCE"];
        var email = configuration["PLAY_RTDN_SERVICE_EMAIL"];
        if (string.IsNullOrWhiteSpace(audience) || string.IsNullOrWhiteSpace(email) ||
            !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || authorization.Length > 8192)
            return false;
        var keys = await metadata.GetConfigurationAsync(ct);
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        try
        {
            var principal = handler.ValidateToken(authorization[7..], new TokenValidationParameters
            {
                ValidIssuers = ["https://accounts.google.com", "accounts.google.com"],
                ValidAudience = audience,
                IssuerSigningKeys = keys.SigningKeys,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ValidateIssuerSigningKey = true,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromMinutes(1)
            }, out _);
            return principal.FindFirst("email")?.Value == email &&
                string.Equals(principal.FindFirst("email_verified")?.Value, "true", StringComparison.OrdinalIgnoreCase);
        }
        catch (SecurityTokenSignatureKeyNotFoundException)
        {
            metadata.RequestRefresh();
            throw;
        }
        catch (Exception error) when (error is SecurityTokenException or ArgumentException)
        {
            return false;
        }
    }
}
