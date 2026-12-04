using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Greenart.Api.Configuration;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Admin;
using Greenart.Api.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1/admin/auth")]
public sealed class AdminAuthController(
    GreenartDbContext db,
    AuthOptions authOptions,
    IAdminSecurityAuditStore securityAuditStore,
    ILogger<AdminAuthController> logger) : ControllerBase
{
    private const string RefreshCookieName = "greenart_admin_refresh";
    private const int AccessTokenMinutes = 15;
    private const int RefreshTokenDays = 7;

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(AdminLoginResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Login([FromBody] AdminLoginRequest request, CancellationToken cancellationToken)
    {
        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Unauthorized(new { error = "Invalid administrator credentials." });
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email, cancellationToken);
        if (user is null ||
            user.Role != UserRole.Administrator ||
            user.AccountStatus != AccountStatus.Active ||
            !user.IsEmailVerified ||
            string.IsNullOrWhiteSpace(user.PasswordHash) ||
            string.IsNullOrWhiteSpace(user.PasswordSalt) ||
            !AuthService.VerifyPassword(request.Password, user.PasswordHash, user.PasswordSalt))
        {
            securityAuditStore.Record(
                "AdminLoginFailed",
                $"Failed administrator login attempt for {MaskEmail(email)}.",
                actorUserId: user?.Id);
            logger.LogWarning("Failed administrator login attempt.");
            return Unauthorized(new { error = "Invalid administrator credentials." });
        }

        var (rawRefresh, refreshEntity) = CreateRefreshToken(user.Id);
        user.LastLoginAtUtc = DateTime.UtcNow;
        db.UserRefreshTokens.Add(refreshEntity);
        await db.SaveChangesAsync(cancellationToken);

        SetRefreshCookie(rawRefresh, refreshEntity.ExpiresAtUtc);
        securityAuditStore.Record(
            "AdminLoginSuccess",
            $"Administrator {user.FullName} signed in.",
            actorUserId: user.Id);

        var accessToken = GenerateAccessToken(user);
        return Ok(new AdminLoginResponse
        {
            AccessToken = accessToken,
            ExpiresInSeconds = AccessTokenMinutes * 60,
            Admin = ToAdminDto(user)
        });
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(AdminLoginResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        if (!HasValidCsrfHeader())
        {
            return BadRequest(new { error = "Missing required request header." });
        }

        if (!Request.Cookies.TryGetValue(RefreshCookieName, out var rawToken) || string.IsNullOrWhiteSpace(rawToken))
        {
            return Unauthorized(new { error = "Administrator session has expired." });
        }

        var tokenHash = HashToken(rawToken);
        var existing = await db.UserRefreshTokens
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        if (existing is null || existing.RevokedAtUtc is not null || existing.ExpiresAtUtc <= DateTime.UtcNow)
        {
            ClearRefreshCookie();
            return Unauthorized(new { error = "Administrator session is invalid or expired." });
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == existing.UserId, cancellationToken);
        if (user is null || user.Role != UserRole.Administrator || user.AccountStatus != AccountStatus.Active)
        {
            existing.RevokedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            ClearRefreshCookie();
            securityAuditStore.Record(
                "SessionRevoked",
                "Administrator refresh rejected due to inactive or non-admin account.",
                actorUserId: existing.UserId);
            return Forbid();
        }

        existing.RevokedAtUtc = DateTime.UtcNow;
        var (newRawRefresh, newEntity) = CreateRefreshToken(user.Id);
        db.UserRefreshTokens.Add(newEntity);
        await db.SaveChangesAsync(cancellationToken);

        SetRefreshCookie(newRawRefresh, newEntity.ExpiresAtUtc);
        return Ok(new AdminLoginResponse
        {
            AccessToken = GenerateAccessToken(user),
            ExpiresInSeconds = AccessTokenMinutes * 60,
            Admin = ToAdminDto(user)
        });
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (!HasValidCsrfHeader())
        {
            return BadRequest(new { error = "Missing required request header." });
        }

        Guid? actorId = null;
        if (Request.Cookies.TryGetValue(RefreshCookieName, out var rawToken) && !string.IsNullOrWhiteSpace(rawToken))
        {
            var tokenHash = HashToken(rawToken);
            var existing = await db.UserRefreshTokens
                .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);
            if (existing is not null && existing.RevokedAtUtc is null)
            {
                existing.RevokedAtUtc = DateTime.UtcNow;
                actorId = existing.UserId;
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        ClearRefreshCookie();
        securityAuditStore.Record(
            "AdminLogout",
            "Administrator signed out and refresh session was revoked.",
            actorUserId: actorId);
        return Ok(new { message = "Signed out." });
    }

    [HttpGet("me")]
    [Authorize(Policy = "AdministratorPolicy")]
    [ProducesResponseType(typeof(AdminSessionUserDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(raw, out var userId))
        {
            return Unauthorized(new { error = "Invalid user identity." });
        }

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null || user.Role != UserRole.Administrator || user.AccountStatus != AccountStatus.Active)
        {
            return Forbid();
        }

        return Ok(ToAdminDto(user));
    }

    private bool HasValidCsrfHeader() =>
        Request.Headers.TryGetValue("X-Requested-With", out var val) &&
        string.Equals(val.ToString(), "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

    private void SetRefreshCookie(string rawToken, DateTime expiresAtUtc)
    {
        Response.Cookies.Append(RefreshCookieName, rawToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/api/v1/admin/auth",
            Expires = new DateTimeOffset(expiresAtUtc)
        });
    }

    private void ClearRefreshCookie()
    {
        Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/api/v1/admin/auth"
        });
    }

    private string GenerateAccessToken(UserEntity user)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(authOptions.JwtSecretKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var now = DateTime.UtcNow;

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim("name", user.FullName),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim("role", user.Role.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: authOptions.JwtIssuer,
            audience: authOptions.JwtAudience,
            claims: claims,
            notBefore: now,
            expires: now.AddMinutes(AccessTokenMinutes),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static (string RawToken, UserRefreshTokenEntity Entity) CreateRefreshToken(Guid userId)
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        var entity = new UserRefreshTokenEntity
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = HashToken(raw),
            CreatedAtUtc = DateTime.UtcNow,
            ExpiresAtUtc = DateTime.UtcNow.AddDays(RefreshTokenDays)
        };
        return (raw, entity);
    }

    private static string HashToken(string raw)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(bytes);
    }

    private static AdminSessionUserDto ToAdminDto(UserEntity user) => new()
    {
        Id = user.Id,
        Email = user.Email,
        FullName = user.FullName,
        Role = user.Role.ToString()
    };

    private static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 1) return "***";
        return $"{email[0]}***{email[at..]}";
    }
}
