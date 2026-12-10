namespace Greenart.Api.Models;

public enum UserRole
{
    Customer = 0,
    Reviewer = 1,
    Administrator = 2
}

public enum AccountStatus
{
    Active = 0,
    Suspended = 1,
    Deactivated = 2
}

public enum SellerType
{
    IndividualOwner = 0,
    Promoter = 1,
    LicensedAgent = 2
}

public sealed class UserEntity
{
    public Guid Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string GoogleSubjectId { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public UserRole Role { get; set; } = UserRole.Customer;
    public AccountStatus AccountStatus { get; set; } = AccountStatus.Active;
    public bool IsSellerVerified { get; set; }
    public SellerType SellerType { get; set; } = SellerType.IndividualOwner;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? LastLoginAtUtc { get; set; }
    public string? PasswordHash { get; set; }
    public string? PasswordSalt { get; set; }
    public string? OtpHash { get; set; }
    public DateTime? OtpExpiresAtUtc { get; set; }
    public bool IsEmailVerified { get; set; }
    public int RecoveryAttempts { get; set; }
    public DateTime? RecoveryRequestedAt { get; set; }

    public ICollection<UserRefreshTokenEntity> RefreshTokens { get; set; } = new List<UserRefreshTokenEntity>();
}

public sealed class UserRefreshTokenEntity
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }

    public UserEntity? User { get; set; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresAtUtc;
    public bool IsRevoked => RevokedAtUtc.HasValue;
    public bool IsActive => !IsRevoked && !IsExpired;
}
