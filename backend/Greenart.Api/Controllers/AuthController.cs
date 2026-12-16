using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Greenart.Api.Controllers;

[ApiController]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    [HttpPost("/api/v1/auth/apple/challenge")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    [ResponseCache(NoStore = true)]
    public IActionResult AppleChallenge([FromServices] AppleIdentity apple) =>
        apple.Challenge() is string nonce ? Ok(new { nonce }) : StatusCode(503);

    [HttpPost("/api/v1/auth/apple")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> AppleLogin([FromBody] ExternalLoginRequest request, CancellationToken ct) =>
        ToActionResult(await authService.LoginWithAppleAsync(request, ct));

    [HttpPost("/api/v1/auth/google")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GoogleLogin([FromBody] ExternalLoginRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await authService.LoginWithGoogleAsync(request, cancellationToken));

    [HttpPost("/api/v1/auth/register/request-otp")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(RequestOtpResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> RequestOtp([FromBody] RequestOtpRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await authService.RequestOtpAsync(request, cancellationToken));

    [HttpPost("/api/v1/auth/register/verify-otp")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(VerifyOtpResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> VerifyOtp([FromBody] VerifyOtpRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await authService.VerifyOtpAsync(request, cancellationToken));

    [HttpPost("/api/v1/auth/register/complete")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> CompleteRegistration([FromBody] CompleteRegistrationRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await authService.CompleteRegistrationAsync(request, cancellationToken));

    [HttpPost("/api/v1/auth/login")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Login([FromBody] PasswordLoginRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await authService.LoginWithPasswordAsync(request, cancellationToken));

    [HttpPost("/api/v1/auth/refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthTokensResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await authService.RefreshAsync(request, cancellationToken));

    [HttpPost("/api/v1/auth/revoke")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Revoke([FromBody] RevokeTokenRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await authService.RevokeAsync(request, cancellationToken));

    [HttpPost("/api/v1/auth/forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(RequestOtpResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await authService.ForgotPasswordAsync(request, cancellationToken));

    [HttpPost("/api/v1/auth/forgot-password/verify")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> VerifyRecovery([FromBody] VerifyRecoveryRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await authService.VerifyRecoveryAsync(request, cancellationToken));

    [HttpPost("/api/v1/auth/reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await authService.ResetPasswordAsync(request, cancellationToken));

    [HttpGet("/api/v1/me")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMe(CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await authService.GetProfileAsync(userId.Value, cancellationToken));
    }

    [HttpPut("/api/v1/me")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateMe([FromBody] UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await authService.UpdateProfileAsync(userId.Value, request, cancellationToken));
    }

    [HttpPost("/api/v1/me/delete")]
    [Authorize(Policy = "CustomerPolicy")]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> DeleteMe([FromBody] DeleteAccountRequest request, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized();
        return ToActionResult(await authService.DeleteAccountAsync(userId.Value, request, cancellationToken));
    }

    [HttpPost("/api/v1/auth/change-password")]
    [EnableRateLimiting("AuthRateLimit")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await authService.ChangePasswordAsync(userId.Value, request, cancellationToken));
    }

    private Guid? GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                  User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private IActionResult ToActionResult<T>(AuthServiceResult<T> result)
    {
        if (result.IsSuccess)
        {
            return StatusCode(result.StatusCode, result.Data);
        }

        return StatusCode(result.StatusCode, new { error = result.ErrorMessage ?? "Authentication request failed." });
    }
}
