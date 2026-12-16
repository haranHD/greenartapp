using System.ComponentModel.DataAnnotations;

namespace Greenart.Api.Contracts.Requests;

public sealed class ExternalLoginRequest
{
    [Required]
    public string IdToken { get; set; } = string.Empty;
}

public sealed class RequestOtpRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(25)]
    public string? PhoneNumber { get; set; }
}

public sealed class VerifyOtpRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, MinLength(4), MaxLength(12)]
    public string Otp { get; set; } = string.Empty;
}

public sealed class CompleteRegistrationRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, MinLength(6), MaxLength(128)]
    public string Password { get; set; } = string.Empty;

    [Required]
    public string TempVerificationToken { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? FullName { get; set; }

    [MaxLength(25)]
    public string? PhoneNumber { get; set; }
}

public sealed class PasswordLoginRequest
{
    [Required]
    public string EmailOrUsername { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public sealed class RefreshTokenRequest
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}

public sealed class RevokeTokenRequest
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}

public sealed class UpdateProfileRequest
{
    [Required, MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(25)]
    public string? PhoneNumber { get; set; }

    [MaxLength(1000)]
    public string? AvatarUrl { get; set; }
}

public sealed class ChangePasswordRequest
{
    [Required, MaxLength(128)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, MinLength(8), MaxLength(128)]
    public string NewPassword { get; set; } = string.Empty;

    [Compare(nameof(NewPassword))]
    public string? ConfirmPassword { get; set; }
}

public class ForgotPasswordRequest
{
    [Required, EmailAddress, MaxLength(254)]
    public string Email { get; set; } = string.Empty;
}

public sealed class VerifyRecoveryRequest : ForgotPasswordRequest
{
    [Required, RegularExpression("^[0-9]{6}$")]
    public string Otp { get; set; } = string.Empty;
}

public sealed class ResetPasswordRequest : ForgotPasswordRequest
{
    [Required, StringLength(64, MinimumLength = 64)]
    public string RecoveryToken { get; set; } = string.Empty;

    [Required, MinLength(8), MaxLength(128)]
    public string NewPassword { get; set; } = string.Empty;

    [Required, Compare(nameof(NewPassword))]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class DeleteAccountRequest
{
    [MaxLength(128)]
    public string? Password { get; set; }

    [MaxLength(8192)]
    public string? GoogleIdToken { get; set; }
    [MaxLength(8192)]
    public string? AppleIdToken { get; set; }
}
