using System.Collections.Concurrent;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Greenart.Api.Configuration;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.IdentityModel.Tokens;

namespace Greenart.Api.Services.Auth;

public sealed record AuthServiceResult<T>(bool IsSuccess, int StatusCode, T? Data, string? ErrorMessage);

public interface IAuthService
{
    Task<AuthServiceResult<RequestOtpResponse>> RequestOtpAsync(RequestOtpRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<VerifyOtpResponse>> VerifyOtpAsync(VerifyOtpRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<AuthResponse>> CompleteRegistrationAsync(CompleteRegistrationRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<AuthResponse>> LoginWithPasswordAsync(PasswordLoginRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<AuthResponse>> LoginWithAppleAsync(ExternalLoginRequest request, CancellationToken ct);
    Task<AuthServiceResult<AuthResponse>> LoginWithGoogleAsync(ExternalLoginRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<AuthTokensResponse>> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<object>> RevokeAsync(RevokeTokenRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<UserProfileDto>> GetProfileAsync(Guid userId, CancellationToken cancellationToken);
    Task<AuthServiceResult<UserProfileDto>> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<object>> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<RequestOtpResponse>> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<RecoveryAuthorizationResponse>> VerifyRecoveryAsync(VerifyRecoveryRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<object>> DeleteAccountAsync(Guid userId, DeleteAccountRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult<object>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken);
}

public sealed class AuthService(
    IServiceProvider serviceProvider,
    AuthOptions authOptions,
    IEmailSender emailSender,
    IHttpClientFactory httpClientFactory,
    ILogger<AuthService> logger, RecoveryEmailQueue? recoveryQueue = null) : IAuthService
{
    private const int AccessTokenMinutes = 60;
    private const int RefreshTokenDays = 30;
    private const int OtpLifetimeMinutes = 5;
    private const int RegistrationTokenLifetimeMinutes = 15;
    private const int MaxOtpAttempts = 5;
    private const string RegistrationTokenPrefix = "registration:";
    private const string ResetOtpPrefix = "reset-otp:";
    private const string RecoveryTokenPrefix = "reset-authorized:";
    private const int RecoveryResendSeconds = 60;

    private static readonly ConcurrentDictionary<string, int> OtpFailedAttempts = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> RefreshLocks = new(StringComparer.Ordinal);

    private GreenartDbContext? TryGetDbContext() =>
        serviceProvider.GetService<GreenartDbContext>();

    public async Task<AuthServiceResult<RequestOtpResponse>> RequestOtpAsync(
        RequestOtpRequest request,
        CancellationToken cancellationToken)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<RequestOtpResponse>();

        var email = request.Email.Trim().ToLowerInvariant();
        var fullName = request.FullName.Trim();
        var phone = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        var existingUser = await db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (existingUser is not null && !string.IsNullOrWhiteSpace(existingUser.PasswordHash) && existingUser.IsEmailVerified)
        {
            return new AuthServiceResult<RequestOtpResponse>(
                false,
                StatusCodes.Status409Conflict,
                null,
                "An account with this email already exists. Please sign in instead.");
        }

        var otpCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString("D6", CultureInfo.InvariantCulture);
        var otpHash = HashSha256(otpCode);
        var expiresAt = DateTime.UtcNow.AddMinutes(OtpLifetimeMinutes);

        if (existingUser is null)
        {
            existingUser = new UserEntity
            {
                Id = Guid.NewGuid(),
                Email = email,
                FullName = fullName,
                PhoneNumber = phone,
                GoogleSubjectId = $"email:{email}",
                Role = UserRole.Customer,
                AccountStatus = AccountStatus.Active,
                IsSellerVerified = false,
                SellerType = SellerType.IndividualOwner,
                CreatedAtUtc = DateTime.UtcNow,
                IsEmailVerified = false,
                OtpHash = otpHash,
                OtpExpiresAtUtc = expiresAt
            };
            db.Users.Add(existingUser);
        }
        else
        {
            existingUser.FullName = fullName;
            if (phone is not null)
            {
                existingUser.PhoneNumber = phone;
            }
            existingUser.OtpHash = otpHash;
            existingUser.OtpExpiresAtUtc = expiresAt;
        }

        OtpFailedAttempts.TryRemove($"reg:{email}", out _);
        await db.SaveChangesAsync(cancellationToken);

        var sent = await emailSender.SendOtpEmailAsync(email, fullName, otpCode, cancellationToken);
        if (!sent)
        {
            return new AuthServiceResult<RequestOtpResponse>(
                false,
                StatusCodes.Status503ServiceUnavailable,
                null,
                "Verification email service is currently unavailable.");
        }

        return new AuthServiceResult<RequestOtpResponse>(
            true,
            StatusCodes.Status200OK,
            new RequestOtpResponse
            {
                Message = "Verification code sent to your email.",
                Email = email
            },
            null);
    }

    public async Task<AuthServiceResult<VerifyOtpResponse>> VerifyOtpAsync(
        VerifyOtpRequest request,
        CancellationToken cancellationToken)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<VerifyOtpResponse>();

        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

        if (user is null || string.IsNullOrWhiteSpace(user.OtpHash) ||
            user.OtpHash.StartsWith(RegistrationTokenPrefix, StringComparison.Ordinal) ||
            user.OtpHash.StartsWith(ResetOtpPrefix, StringComparison.Ordinal) ||
            user.OtpHash.StartsWith(RecoveryTokenPrefix, StringComparison.Ordinal))
        {
            return new AuthServiceResult<VerifyOtpResponse>(false, StatusCodes.Status400BadRequest, null, "No pending verification code found for this email.");
        }

        if (!user.OtpExpiresAtUtc.HasValue || user.OtpExpiresAtUtc.Value < DateTime.UtcNow)
        {
            return new AuthServiceResult<VerifyOtpResponse>(false, StatusCodes.Status400BadRequest, null, "Verification code has expired. Please request a new one.");
        }

        var attemptKey = $"reg:{email}";
        var expectedHash = HashSha256(request.Otp.Trim());
        if (!FixedEquals(expectedHash, user.OtpHash))
        {
            var attempts = OtpFailedAttempts.AddOrUpdate(attemptKey, 1, (_, prev) => prev + 1);
            if (attempts >= MaxOtpAttempts)
            {
                user.OtpHash = null;
                user.OtpExpiresAtUtc = null;
                await db.SaveChangesAsync(cancellationToken);
                OtpFailedAttempts.TryRemove(attemptKey, out _);
                return new AuthServiceResult<VerifyOtpResponse>(false, StatusCodes.Status429TooManyRequests, null, "Too many invalid attempts. Please request a new verification code.");
            }

            return new AuthServiceResult<VerifyOtpResponse>(false, StatusCodes.Status400BadRequest, null, "Invalid verification code.");
        }

        OtpFailedAttempts.TryRemove(attemptKey, out _);
        var tempToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        user.IsEmailVerified = true;
        user.OtpHash = $"{RegistrationTokenPrefix}{HashSha256(tempToken)}";
        user.OtpExpiresAtUtc = DateTime.UtcNow.AddMinutes(RegistrationTokenLifetimeMinutes);

        await db.SaveChangesAsync(cancellationToken);

        return new AuthServiceResult<VerifyOtpResponse>(
            true,
            StatusCodes.Status200OK,
            new VerifyOtpResponse
            {
                Success = true,
                Message = "Email verified successfully.",
                TempVerificationToken = tempToken
            },
            null);
    }

    public async Task<AuthServiceResult<AuthResponse>> CompleteRegistrationAsync(
        CompleteRegistrationRequest request,
        CancellationToken cancellationToken)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<AuthResponse>();

        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

        if (user is null || !user.IsEmailVerified || string.IsNullOrWhiteSpace(user.OtpHash) ||
            !user.OtpHash.StartsWith(RegistrationTokenPrefix, StringComparison.Ordinal))
        {
            return new AuthServiceResult<AuthResponse>(false, StatusCodes.Status400BadRequest, null, "Email verification is required before completing registration.");
        }

        if (!user.OtpExpiresAtUtc.HasValue || user.OtpExpiresAtUtc.Value < DateTime.UtcNow)
        {
            return new AuthServiceResult<AuthResponse>(false, StatusCodes.Status400BadRequest, null, "Verification session expired. Please request a new code.");
        }

        var storedTokenHash = user.OtpHash[RegistrationTokenPrefix.Length..];
        var providedTokenHash = HashSha256(request.TempVerificationToken.Trim());
        if (!FixedEquals(providedTokenHash, storedTokenHash))
        {
            return new AuthServiceResult<AuthResponse>(false, StatusCodes.Status400BadRequest, null, "Invalid verification token.");
        }

        var (hash, salt) = HashPassword(request.Password);
        user.PasswordHash = hash;
        user.PasswordSalt = salt;
        user.Role = UserRole.Customer; // Strictly enforce Customer role on self-registration
        user.AccountStatus = AccountStatus.Active;
        user.OtpHash = null;
        user.OtpExpiresAtUtc = null;
        if (!string.IsNullOrWhiteSpace(request.FullName))
        {
            user.FullName = request.FullName.Trim();
        }
        if (!string.IsNullOrWhiteSpace(request.PhoneNumber))
        {
            user.PhoneNumber = request.PhoneNumber.Trim();
        }
        user.LastLoginAtUtc = DateTime.UtcNow;

        return await IssueSessionAsync(db, user, cancellationToken);
    }

    public async Task<AuthServiceResult<AuthResponse>> LoginWithPasswordAsync(
        PasswordLoginRequest request,
        CancellationToken cancellationToken)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<AuthResponse>();

        var identifier = request.EmailOrUsername.Trim().ToLowerInvariant();
        Guid userId;
        if (identifier.Contains('@'))
        {
            userId = await db.Users.Where(row => row.Email == identifier).Select(row => row.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }
        else
        {
            var matches = await db.Users.Where(row => row.Email.StartsWith(identifier + "@"))
                .Select(row => row.Id).Take(2).ToListAsync(cancellationToken);
            userId = matches.Count == 1 ? matches[0] : Guid.Empty;
        }
        await using var transaction = userId == Guid.Empty ? null : await LockAccountAsync(db, userId, null, cancellationToken);
        var user = userId == Guid.Empty ? null : await db.Users.FirstOrDefaultAsync(row => row.Id == userId, cancellationToken);

        if (user is null || string.IsNullOrWhiteSpace(user.PasswordHash) || string.IsNullOrWhiteSpace(user.PasswordSalt))
        {
            return new AuthServiceResult<AuthResponse>(false, StatusCodes.Status401Unauthorized, null, "Invalid email/username or password.");
        }

        if (!VerifyPassword(request.Password, user.PasswordHash, user.PasswordSalt))
        {
            return new AuthServiceResult<AuthResponse>(false, StatusCodes.Status401Unauthorized, null, "Invalid email/username or password.");
        }

        if (!user.IsEmailVerified)
        {
            return new AuthServiceResult<AuthResponse>(false, StatusCodes.Status403Forbidden, null, "Please verify your email address before signing in.");
        }

        if (user.AccountStatus != AccountStatus.Active)
        {
            return new AuthServiceResult<AuthResponse>(false, StatusCodes.Status403Forbidden, null, $"Your account is {user.AccountStatus}. Please contact support.");
        }

        user.LastLoginAtUtc = DateTime.UtcNow;
        var issued = await IssueSessionAsync(db, user, cancellationToken);
        if (issued.IsSuccess && transaction is not null) await transaction.CommitAsync(cancellationToken);
        return issued;
    }

    public async Task<AuthServiceResult<AuthResponse>> LoginWithAppleAsync(ExternalLoginRequest request, CancellationToken ct) =>
        await ExternalLoginAsync(await serviceProvider.GetRequiredService<AppleIdentity>().ValidateAsync(request.IdToken, ct), true, ct);

    public async Task<AuthServiceResult<AuthResponse>> LoginWithGoogleAsync(ExternalLoginRequest request, CancellationToken ct) =>
        await ExternalLoginAsync(await ValidateGoogleIdTokenAsync(request.IdToken, ct), false, ct);

    private async Task<AuthServiceResult<AuthResponse>> ExternalLoginAsync(ExternalIdentity? identity, bool apple, CancellationToken cancellationToken)
    {
        if (identity is null) return new(false, 401, null, "Invalid or expired identity token.");
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<AuthResponse>();

        var user = await db.Users.FirstOrDefaultAsync(u => u.GoogleSubjectId == identity.Subject, cancellationToken);
        if (user is null)
        {
            var existingByEmail = await db.Users.FirstOrDefaultAsync(u => u.Email == identity.Email, cancellationToken);
            if (existingByEmail is not null)
            {
                if (apple || existingByEmail.GoogleSubjectId.StartsWith("apple:", StringComparison.Ordinal))
                    return new(false, 409, null, "Use your existing sign-in method for this email.");
                if (!existingByEmail.IsEmailVerified)
                {
                    return new AuthServiceResult<AuthResponse>(
                        false,
                        StatusCodes.Status403Forbidden,
                        null,
                        "An unverified account with this email already exists. Complete email verification before linking Google sign-in.");
                }

                user = existingByEmail;
                user.GoogleSubjectId = identity.Subject;
            }
            else
            {
                user = new UserEntity
                {
                    Id = Guid.NewGuid(),
                    Email = identity.Email,
                    FullName = identity.Name ?? identity.Email.Split('@')[0],
                    GoogleSubjectId = identity.Subject,
                    AvatarUrl = identity.Picture,
                    Role = UserRole.Customer,
                    AccountStatus = AccountStatus.Active,
                    IsSellerVerified = false,
                    SellerType = SellerType.IndividualOwner,
                    CreatedAtUtc = DateTime.UtcNow,
                    IsEmailVerified = true,
                    LastLoginAtUtc = DateTime.UtcNow
                };
                db.Users.Add(user);
            }
        }

        if (user.AccountStatus != AccountStatus.Active)
        {
            return new AuthServiceResult<AuthResponse>(false, StatusCodes.Status403Forbidden, null, $"Your account is {user.AccountStatus}. Please contact support.");
        }

        user.IsEmailVerified = true;
        if (!string.IsNullOrWhiteSpace(identity.Picture))
        {
            user.AvatarUrl = identity.Picture;
        }
        user.LastLoginAtUtc = DateTime.UtcNow;

        return await IssueSessionAsync(db, user, cancellationToken);
    }

    public async Task<AuthServiceResult<AuthTokensResponse>> RefreshAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<AuthTokensResponse>();

        var tokenHash = HashSha256(request.RefreshToken.Trim());
        var gate = RefreshLocks.GetOrAdd(tokenHash, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var userId = await db.UserRefreshTokens.Where(row => row.TokenHash == tokenHash)
                .Select(row => row.UserId).FirstOrDefaultAsync(cancellationToken);
            if (userId == Guid.Empty)
                return new(false, StatusCodes.Status401Unauthorized, null, "Invalid or expired refresh token.");
            await using var transaction = await LockAccountAsync(db, userId, null, cancellationToken);
            var existing = await db.UserRefreshTokens
                .Include(t => t.User)
                .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

            if (existing is null || !existing.IsActive || existing.User is null || existing.User.AccountStatus != AccountStatus.Active)
            {
                return new AuthServiceResult<AuthTokensResponse>(false, StatusCodes.Status401Unauthorized, null, "Invalid or expired refresh token.");
            }

            if (string.IsNullOrWhiteSpace(authOptions.JwtSecretKey))
            {
                return new AuthServiceResult<AuthTokensResponse>(false, StatusCodes.Status503ServiceUnavailable, null, "JWT signing key is not configured.");
            }

            existing.RevokedAtUtc = DateTime.UtcNow;
            var (rawRefresh, refreshEntity) = CreateRefreshToken(existing.User.Id);
            db.UserRefreshTokens.Add(refreshEntity);
            await db.SaveChangesAsync(cancellationToken);

            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
            var accessToken = GenerateAccessToken(existing.User);
            return new AuthServiceResult<AuthTokensResponse>(
                true,
                StatusCodes.Status200OK,
                new AuthTokensResponse
                {
                    AccessToken = accessToken,
                    RefreshToken = rawRefresh,
                    TokenType = "Bearer",
                    ExpiresIn = AccessTokenMinutes * 60
                },
                null);
        }
        finally
        {
            gate.Release();
            if (gate.CurrentCount == 1)
            {
                RefreshLocks.TryRemove(tokenHash, out _);
            }
        }
    }

    public async Task<AuthServiceResult<object>> RevokeAsync(
        RevokeTokenRequest request,
        CancellationToken cancellationToken)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<object>();

        var tokenHash = HashSha256(request.RefreshToken.Trim());
        var existing = await db.UserRefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);
        if (existing is not null && !existing.RevokedAtUtc.HasValue)
        {
            existing.RevokedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        return new AuthServiceResult<object>(true, StatusCodes.Status200OK, new { revoked = true }, null);
    }

    public async Task<AuthServiceResult<UserProfileDto>> GetProfileAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<UserProfileDto>();

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return new AuthServiceResult<UserProfileDto>(false, StatusCodes.Status404NotFound, null, "User not found.");
        }

        return new AuthServiceResult<UserProfileDto>(true, StatusCodes.Status200OK, ToUserProfile(user), null);
    }

    public async Task<AuthServiceResult<UserProfileDto>> UpdateProfileAsync(
        Guid userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<UserProfileDto>();

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return new AuthServiceResult<UserProfileDto>(false, StatusCodes.Status404NotFound, null, "User not found.");
        }

        user.FullName = request.FullName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        user.AvatarUrl = string.IsNullOrWhiteSpace(request.AvatarUrl) ? null : request.AvatarUrl.Trim();
        await db.SaveChangesAsync(cancellationToken);

        return new AuthServiceResult<UserProfileDto>(true, StatusCodes.Status200OK, ToUserProfile(user), null);
    }

    public async Task<AuthServiceResult<object>> ChangePasswordAsync(
        Guid userId, ChangePasswordRequest request, CancellationToken ct)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<object>();
        await using var transaction = await LockAccountAsync(db, userId, null, ct);
        var user = await db.Users.FirstOrDefaultAsync(row => row.Id == userId, ct);
        if (!CanRecover(user))
            return new(false, StatusCodes.Status400BadRequest, null, "This account uses Google sign-in.");
        if (!VerifyPassword(request.CurrentPassword, user!.PasswordHash!, user.PasswordSalt!))
            return new(false, StatusCodes.Status400BadRequest, null, "Current password is incorrect.");
        if (request.CurrentPassword == request.NewPassword)
            return new(false, StatusCodes.Status400BadRequest, null, "Choose a password different from your current password.");
        if (request.NewPassword.Length is < 8 or > 128 ||
            (request.ConfirmPassword is not null && request.NewPassword != request.ConfirmPassword))
            return new(false, StatusCodes.Status400BadRequest, null, "Enter matching new passwords of at least eight characters.");

        await SavePasswordAsync(db, user, request.NewPassword, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return new(true, StatusCodes.Status200OK, new { message = "Password updated successfully." }, null);
    }

    public async Task<AuthServiceResult<RequestOtpResponse>> ForgotPasswordAsync(
        ForgotPasswordRequest request, CancellationToken ct)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<RequestOtpResponse>();
        var email = NormalizeRecoveryEmail(request.Email);
        string? code = null;
        string? name = null;
        var now = DateTime.UtcNow;
        await using (var transaction = await LockAccountAsync(db, null, email, ct))
        {
            var user = await db.Users.FirstOrDefaultAsync(row => row.Email == email, ct);
            if (CanRecover(user) && (user!.RecoveryRequestedAt is null ||
                user.RecoveryRequestedAt <= now.AddSeconds(-RecoveryResendSeconds)))
            {
                code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString("D6", CultureInfo.InvariantCulture);
                user.OtpHash = ResetOtpPrefix + HashRecoveryCode(user.Id, code);
                user.OtpExpiresAtUtc = now.AddMinutes(OtpLifetimeMinutes);
                user.RecoveryRequestedAt = now;
                user.RecoveryAttempts = 0;
                name = user.FullName;
                await db.SaveChangesAsync(ct);
            }
            if (transaction is not null) await transaction.CommitAsync(ct);
        }

        // Use the same response for missing, cooldown-limited, and Google-only accounts.
        if (code is not null)
        {
            if (recoveryQueue is null)
                await emailSender.SendOtpEmailAsync(email, name!, code, ct);
            else if (!recoveryQueue.Enqueue(email, name!, code, now.AddMinutes(OtpLifetimeMinutes)))
                logger.LogWarning("Password recovery delivery queue is full.");
        }
        return new(true, StatusCodes.Status200OK, new RequestOtpResponse
        {
            Message = "If this email can receive a recovery code, we’ll send one shortly.",
            Email = email,
            ExpiresIn = OtpLifetimeMinutes * 60,
            ResendAfter = RecoveryResendSeconds
        }, null);
    }

    public async Task<AuthServiceResult<RecoveryAuthorizationResponse>> VerifyRecoveryAsync(
        VerifyRecoveryRequest request, CancellationToken ct)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<RecoveryAuthorizationResponse>();
        var email = NormalizeRecoveryEmail(request.Email);
        await using var transaction = await LockAccountAsync(db, null, email, ct);
        var user = await db.Users.FirstOrDefaultAsync(row => row.Email == email, ct);
        var invalid = new AuthServiceResult<RecoveryAuthorizationResponse>(false, StatusCodes.Status400BadRequest, null,
            "The code is incorrect or expired. Request a new code if needed.");
        var now = DateTime.UtcNow;
        if (!CanRecover(user) || user!.OtpHash is not { } hash || !hash.StartsWith(ResetOtpPrefix, StringComparison.Ordinal) ||
            user.OtpExpiresAtUtc is not { } expiry || expiry <= now || user.RecoveryAttempts >= MaxOtpAttempts)
            return invalid;

        if (!FixedEquals(hash, ResetOtpPrefix + HashRecoveryCode(user.Id, request.Otp)))
        {
            user.RecoveryAttempts++;
            if (user.RecoveryAttempts == MaxOtpAttempts)
            {
                user.OtpHash = null;
                user.OtpExpiresAtUtc = null;
            }
            await db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            return invalid;
        }

        var recoveryToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        user.OtpHash = RecoveryTokenPrefix + HashSha256(recoveryToken);
        user.OtpExpiresAtUtc = now.AddMinutes(OtpLifetimeMinutes);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return new(true, StatusCodes.Status200OK, new(recoveryToken, OtpLifetimeMinutes * 60), null);
    }

    public async Task<AuthServiceResult<object>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<object>();
        var email = NormalizeRecoveryEmail(request.Email);
        await using var transaction = await LockAccountAsync(db, null, email, ct);
        var user = await db.Users.FirstOrDefaultAsync(row => row.Email == email, ct);
        if (!CanRecover(user) || user!.OtpHash is not { } hash ||
            user.OtpExpiresAtUtc is not { } expiry || expiry <= DateTime.UtcNow ||
            !FixedEquals(hash, RecoveryTokenPrefix + HashSha256(request.RecoveryToken)))
            return new(false, StatusCodes.Status400BadRequest, null, "Password recovery has expired. Request a new code.");
        if (request.NewPassword.Length is < 8 or > 128 || request.NewPassword != request.ConfirmPassword)
            return new(false, StatusCodes.Status400BadRequest, null, "Enter matching new passwords of at least eight characters.");

        await SavePasswordAsync(db, user, request.NewPassword, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return new(true, StatusCodes.Status200OK, new { message = "Password reset successfully. Sign in with your new password." }, null);
    }

    public async Task<AuthServiceResult<object>> DeleteAccountAsync(Guid userId, DeleteAccountRequest request, CancellationToken ct)
    {
        var db = TryGetDbContext();
        if (db is null) return DbUnavailable<object>();
        var identity = !string.IsNullOrEmpty(request.AppleIdToken)
            ? await serviceProvider.GetRequiredService<AppleIdentity>().ValidateAsync(request.AppleIdToken, ct)
            : string.IsNullOrEmpty(request.GoogleIdToken) ? null : await ValidateGoogleIdTokenAsync(request.GoogleIdToken, ct);
        await using var transaction = await LockAccountAsync(db, userId, null, ct);
        var user = await db.Users.FirstOrDefaultAsync(row => row.Id == userId, ct);
        if (user is not { AccountStatus: AccountStatus.Active, Role: UserRole.Customer })
            return new(false, StatusCodes.Status403Forbidden, null, "Account deletion is unavailable.");
        var verified = CanRecover(user)
            ? request.Password is not null && VerifyPassword(request.Password, user.PasswordHash!, user.PasswordSalt!)
            : identity is { IssuedAtSeconds: var issued } && identity.Subject == user.GoogleSubjectId &&
              issued >= DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeSeconds() &&
              issued <= DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeSeconds();
        if (!verified)
            return new(false, StatusCodes.Status400BadRequest, null, "Confirm your identity to delete the account.");

        user.AccountStatus = AccountStatus.Deactivated;
        user.Email = $"deleted-{user.Id:N}@accounts.invalid";
        user.GoogleSubjectId = $"deleted:{user.Id:N}";
        user.FullName = "Deleted account";
        user.PhoneNumber = null;
        user.AvatarUrl = null;
        user.PasswordHash = null;
        user.PasswordSalt = null;
        user.IsEmailVerified = false;
        user.IsSellerVerified = false;
        user.OtpHash = null;
        user.OtpExpiresAtUtc = null;
        user.RecoveryAttempts = 0;
        await RevokeAllActiveTokensAsync(db, user.Id, ct);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return new(true, StatusCodes.Status200OK, new { message = "Account deleted." }, null);
    }

    private static string NormalizeRecoveryEmail(string email) => email.Trim().ToLowerInvariant();

    private static bool CanRecover(UserEntity? user) => user is { AccountStatus: AccountStatus.Active, IsEmailVerified: true } &&
        !string.IsNullOrEmpty(user.PasswordHash) && !string.IsNullOrEmpty(user.PasswordSalt);

    private string HashRecoveryCode(Guid user, string otp) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(authOptions.JwtSecretKey),
            Encoding.UTF8.GetBytes($"{user:N}:{otp}")));

    private static async Task<IDbContextTransaction?> LockAccountAsync(GreenartDbContext db, Guid? id,
        string? email, CancellationToken ct)
    {
        if (!db.Database.IsRelational()) return null;
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            if (id is { } userId)
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM public.users WHERE id = {userId} FOR UPDATE", ct);
            else
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM public.users WHERE email = {email} FOR UPDATE", ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private static async Task SavePasswordAsync(GreenartDbContext db, UserEntity user, string password, CancellationToken ct)
    {
        (user.PasswordHash, user.PasswordSalt) = HashPassword(password);
        user.OtpHash = null;
        user.OtpExpiresAtUtc = null;
        user.RecoveryAttempts = 0;
        await RevokeAllActiveTokensAsync(db, user.Id, ct);
        await db.SaveChangesAsync(ct);
    }

    private static async Task RevokeAllActiveTokensAsync(
        GreenartDbContext db,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var activeTokens = await db.UserRefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.RevokedAtUtc = now;
        }
    }

    private async Task<AuthServiceResult<AuthResponse>> IssueSessionAsync(
        GreenartDbContext db,
        UserEntity user,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(authOptions.JwtSecretKey))
        {
            return new AuthServiceResult<AuthResponse>(false, StatusCodes.Status503ServiceUnavailable, null, "JWT signing key is not configured.");
        }

        var (rawRefresh, refreshEntity) = CreateRefreshToken(user.Id);
        db.UserRefreshTokens.Add(refreshEntity);
        await db.SaveChangesAsync(cancellationToken);

        var accessToken = GenerateAccessToken(user);
        return new AuthServiceResult<AuthResponse>(
            true,
            StatusCodes.Status200OK,
            new AuthResponse
            {
                AccessToken = accessToken,
                RefreshToken = rawRefresh,
                TokenType = "Bearer",
                ExpiresIn = AccessTokenMinutes * 60,
                User = ToUserProfile(user)
            },
            null);
    }

    internal string GenerateAccessToken(UserEntity user)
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
            TokenHash = HashSha256(raw),
            CreatedAtUtc = DateTime.UtcNow,
            ExpiresAtUtc = DateTime.UtcNow.AddDays(RefreshTokenDays)
        };
        return (raw, entity);
    }

    private async Task<ExternalIdentity?> ValidateGoogleIdTokenAsync(string idToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idToken)) return null;

        try
        {
            var client = httpClientFactory.CreateClient("GoogleIdentity");
            using var response = await client.GetAsync(
                $"https://oauth2.googleapis.com/tokeninfo?id_token={Uri.EscapeDataString(idToken.Trim())}",
                cancellationToken);
            if (!response.IsSuccessStatusCode) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return ParseAndValidateGoogleClaims(doc.RootElement, authOptions.GoogleClientIds, DateTimeOffset.UtcNow);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Google ID token validation failed ({Type}).", ex.GetType().Name);
            return null;
        }
    }

    internal static ExternalIdentity? ParseAndValidateGoogleClaims(
        JsonElement root,
        string[] allowedAudiences,
        DateTimeOffset nowUtc)
    {
        var sub = root.TryGetProperty("sub", out var subEl) ? subEl.GetString() : null;
        var email = root.TryGetProperty("email", out var emailEl) ? emailEl.GetString() : null;
        var iss = root.TryGetProperty("iss", out var issEl) ? issEl.GetString() : null;
        var aud = root.TryGetProperty("aud", out var audEl) ? audEl.GetString() : null;
        var expRaw = root.TryGetProperty("exp", out var expEl)
            ? (expEl.ValueKind == JsonValueKind.Number ? expEl.GetInt64() : long.TryParse(expEl.GetString(), out var p) ? p : 0L)
            : 0L;
        var verified = root.TryGetProperty("email_verified", out var verEl) &&
                       (verEl.ValueKind == JsonValueKind.True || verEl.ValueKind == JsonValueKind.String &&
                        string.Equals(verEl.GetString(), "true", StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrWhiteSpace(sub) || string.IsNullOrWhiteSpace(email) || !verified)
        {
            return null;
        }

        if (!string.Equals(iss, "https://accounts.google.com", StringComparison.Ordinal) &&
            !string.Equals(iss, "accounts.google.com", StringComparison.Ordinal))
        {
            return null;
        }

        if (expRaw <= nowUtc.ToUnixTimeSeconds())
        {
            return null;
        }

        if (allowedAudiences.Length > 0 &&
            (string.IsNullOrWhiteSpace(aud) || !allowedAudiences.Contains(aud, StringComparer.Ordinal)))
        {
            return null;
        }

        var name = root.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
        var picture = root.TryGetProperty("picture", out var picEl) ? picEl.GetString() : null;
        var issued = root.TryGetProperty("iat", out var issuedAt)
            ? (issuedAt.ValueKind == JsonValueKind.Number ? issuedAt.GetInt64() :
                issuedAt.ValueKind == JsonValueKind.String && long.TryParse(issuedAt.GetString(), out var parsed) ? parsed : 0L)
            : 0L;
        return new ExternalIdentity(sub.Trim(), email.Trim().ToLowerInvariant(), name, picture, issued);
    }

    internal static (string Hash, string Salt) HashPassword(string password)
    {
        byte[] saltBytes = RandomNumberGenerator.GetBytes(16);
        byte[] hashBytes = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            saltBytes,
            iterations: 100_000,
            HashAlgorithmName.SHA256,
            outputLength: 32);
        return (Convert.ToHexString(hashBytes), Convert.ToHexString(saltBytes));
    }

    internal static bool VerifyPassword(string password, string storedHash, string storedSalt)
    {
        try
        {
            byte[] saltBytes = Convert.FromHexString(storedSalt);
            byte[] expectedHashBytes = Convert.FromHexString(storedHash);
            byte[] computedHashBytes = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password),
                saltBytes,
                iterations: 100_000,
                HashAlgorithmName.SHA256,
                outputLength: 32);
            return CryptographicOperations.FixedTimeEquals(computedHashBytes, expectedHashBytes);
        }
        catch
        {
            return false;
        }
    }

    private static string HashSha256(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static bool FixedEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    private static UserProfileDto ToUserProfile(UserEntity user) => new()
    {
        Id = user.Id.ToString(),
        Email = user.Email,
        FullName = user.FullName,
        PhoneNumber = user.PhoneNumber,
        AvatarUrl = user.AvatarUrl,
        Role = user.Role.ToString(),
        AccountStatus = user.AccountStatus.ToString(),
        HasPassword = CanRecover(user),
        UsesApple = user.GoogleSubjectId.StartsWith("apple:", StringComparison.Ordinal),
        IsSellerVerified = user.IsSellerVerified,
        SellerType = user.SellerType.ToString(),
        CreatedAtUtc = user.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture),
        LastLoginAtUtc = user.LastLoginAtUtc?.ToString("O", CultureInfo.InvariantCulture)
    };

    private static AuthServiceResult<T> DbUnavailable<T>() =>
        new(false, StatusCodes.Status503ServiceUnavailable, default, "The account service is temporarily unavailable.");

    internal sealed record ExternalIdentity(string Subject, string Email, string? Name, string? Picture, long IssuedAtSeconds);
}
