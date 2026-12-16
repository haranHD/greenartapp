namespace Greenart.Api.Contracts.Responses;

public sealed class UserProfileDto
{
    public string Id { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? AvatarUrl { get; set; }
    public string Role { get; set; } = "Customer";
    public string AccountStatus { get; set; } = "Active";
    public bool HasPassword { get; set; }
    public bool UsesApple { get; set; }
    public bool IsSellerVerified { get; set; }
    public string SellerType { get; set; } = "IndividualOwner";
    public string CreatedAtUtc { get; set; } = string.Empty;
    public string? LastLoginAtUtc { get; set; }
}

public sealed class AuthTokensResponse
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public string TokenType { get; set; } = "Bearer";
    public int ExpiresIn { get; set; }
}

public sealed class AuthResponse
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public string TokenType { get; set; } = "Bearer";
    public int ExpiresIn { get; set; }
    public UserProfileDto User { get; set; } = new();
}

public sealed class RequestOtpResponse
{
    public string Message { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public int? ExpiresIn { get; set; }
    public int? ResendAfter { get; set; }
    public string? DevOtpHint { get; set; }
}

public sealed class VerifyOtpResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string TempVerificationToken { get; set; } = string.Empty;
}

public sealed record RecoveryAuthorizationResponse(string RecoveryToken, int ExpiresIn);
