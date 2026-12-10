using System.IdentityModel.Tokens.Jwt;
using System.Text.Json;
using Greenart.Api.Configuration;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Greenart.Api.Tests;

public sealed class AuthServiceTests
{
    private static (AuthService Service, GreenartDbContext Db, CapturingEmailSender Email) CreateHarness(string envName = "Development")
    {
        var services = new ServiceCollection();
        var dbName = $"greenart_auth_test_{Guid.NewGuid():N}";
        services.AddDbContext<GreenartDbContext>(o => o.UseInMemoryDatabase(dbName));
        var sp = services.BuildServiceProvider();
        var db = sp.GetRequiredService<GreenartDbContext>();
        var emailSender = new CapturingEmailSender();
        var authOptions = new AuthOptions
        {
            JwtIssuer = "greenart.group",
            JwtAudience = "greenart-clients",
            JwtSecretKey = "test-signing-key-with-at-least-32-characters!",
            GoogleClientIds = ["test-google-client-id.apps.googleusercontent.com"]
        };

        var service = new AuthService(
            sp,
            authOptions,
            emailSender,
            new NoOpHttpClientFactory(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance);

        return (service, db, emailSender);
    }

    [Fact]
    public void HashPasswordAndVerifyPassword_UsesCompatiblePbkdf2Format()
    {
        var (hash, salt) = AuthService.HashPassword("GreenArt#2026");

        Assert.Equal(64, hash.Length);
        Assert.Equal(32, salt.Length);
        Assert.True(AuthService.VerifyPassword("GreenArt#2026", hash, salt));
        Assert.False(AuthService.VerifyPassword("WrongPassword", hash, salt));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task RegistrationReportsEmailFailureAndAllowsRetry(string environment)
    {
        var (service, _, emailSender) = CreateHarness(environment);
        var request = new RequestOtpRequest { Email = "new@example.com", FullName = "New Customer" };
        emailSender.AcceptEmail = false;

        var failed = await service.RequestOtpAsync(request, CancellationToken.None);
        Assert.False(failed.IsSuccess);
        Assert.Equal(503, failed.StatusCode);
        Assert.Null(failed.Data);

        emailSender.AcceptEmail = true;
        var retried = await service.RequestOtpAsync(request, CancellationToken.None);
        Assert.True(retried.IsSuccess);
        Assert.Null(retried.Data!.DevOtpHint);
        var verified = await service.VerifyOtpAsync(new VerifyOtpRequest
        {
            Email = request.Email,
            Otp = emailSender.LastOtp!
        }, CancellationToken.None);
        Assert.True(verified.IsSuccess);
    }

    [Theory]
    [InlineData(200, "{\"id\":\"queued-message\"}", true)]
    [InlineData(200, "{}", false)]
    [InlineData(403, "{}", false)]
    public async Task ResendOtpRequiresProviderAcceptance(int statusCode, string body, bool accepted)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RESEND_API_KEY"] = "test-api-key",
            ["RESEND_FROM_EMAIL"] = "verification@example.com"
        }).Build();
        using var client = new HttpClient(new StubHttpHandler(async request =>
        {
            Assert.Equal("https://api.resend.com/emails", request.RequestUri!.AbsoluteUri);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("Bearer test-api-key", request.Headers.Authorization!.ToString());
            using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.Equal("verification@example.com", payload.RootElement.GetProperty("from").GetString());
            Assert.Equal("new@example.com", payload.RootElement.GetProperty("to")[0].GetString());
            Assert.Contains("123456", payload.RootElement.GetProperty("text").GetString());
            return new HttpResponseMessage((System.Net.HttpStatusCode)statusCode)
            {
                Content = new StringContent(body)
            };
        }));
        var sender = new ResendEmailSender(client, config, NullLogger<ResendEmailSender>.Instance);

        Assert.Equal(accepted, await sender.SendOtpEmailAsync("new@example.com", "New Customer", "123456", CancellationToken.None));
    }

    [Fact]
    public async Task RegistrationLoginRefreshLogoutAndProfileFlow_WorksEndToEnd()
    {
        var (service, _, emailSender) = CreateHarness("Production");

        // 1. Request OTP
        var otpRes = await service.RequestOtpAsync(new RequestOtpRequest
        {
            Email = "Buyer@Example.com",
            FullName = "Test Buyer",
            PhoneNumber = "+919876543210"
        }, CancellationToken.None);

        Assert.True(otpRes.IsSuccess);
        Assert.Null(otpRes.Data!.DevOtpHint); // Never exposed in Production
        Assert.NotNull(emailSender.LastOtp);

        // 2. Verify OTP
        var verifyRes = await service.VerifyOtpAsync(new VerifyOtpRequest
        {
            Email = "buyer@example.com",
            Otp = emailSender.LastOtp!
        }, CancellationToken.None);

        Assert.True(verifyRes.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(verifyRes.Data!.TempVerificationToken));

        // 3. Complete registration (Customer role enforced)
        var regRes = await service.CompleteRegistrationAsync(new CompleteRegistrationRequest
        {
            Email = "buyer@example.com",
            Password = "Password#123",
            TempVerificationToken = verifyRes.Data.TempVerificationToken
        }, CancellationToken.None);

        Assert.True(regRes.IsSuccess);
        Assert.Equal("Customer", regRes.Data!.User.Role);
        Assert.False(string.IsNullOrWhiteSpace(regRes.Data.AccessToken));

        // 4. Duplicate registration rejected
        var dupRes = await service.RequestOtpAsync(new RequestOtpRequest
        {
            Email = "buyer@example.com",
            FullName = "Duplicate"
        }, CancellationToken.None);
        Assert.False(dupRes.IsSuccess);
        Assert.Equal(409, dupRes.StatusCode);

        // 5. Login with password & invalid password
        var badLogin = await service.LoginWithPasswordAsync(new PasswordLoginRequest
        {
            EmailOrUsername = "buyer@example.com",
            Password = "WrongPassword"
        }, CancellationToken.None);
        Assert.False(badLogin.IsSuccess);
        Assert.Equal(401, badLogin.StatusCode);

        var goodLogin = await service.LoginWithPasswordAsync(new PasswordLoginRequest
        {
            EmailOrUsername = "buyer@example.com",
            Password = "Password#123"
        }, CancellationToken.None);
        Assert.True(goodLogin.IsSuccess);

        // 6. Refresh token rotation & old token rejection
        var oldRefresh = goodLogin.Data!.RefreshToken;
        var rotated = await service.RefreshAsync(new RefreshTokenRequest { RefreshToken = oldRefresh }, CancellationToken.None);
        Assert.True(rotated.IsSuccess);
        Assert.NotEqual(oldRefresh, rotated.Data!.RefreshToken);

        var reuseOld = await service.RefreshAsync(new RefreshTokenRequest { RefreshToken = oldRefresh }, CancellationToken.None);
        Assert.False(reuseOld.IsSuccess);
        Assert.Equal(401, reuseOld.StatusCode);

        // 7. Profile update
        var userId = Guid.Parse(goodLogin.Data.User.Id);
        var updatedProfile = await service.UpdateProfileAsync(userId, new UpdateProfileRequest
        {
            FullName = "Updated Buyer",
            PhoneNumber = "+919999988888"
        }, CancellationToken.None);
        Assert.True(updatedProfile.IsSuccess);
        Assert.Equal("Updated Buyer", updatedProfile.Data!.FullName);
        Assert.Equal("Customer", updatedProfile.Data.Role);

        // 8. Logout / revoke
        var revoke = await service.RevokeAsync(new RevokeTokenRequest { RefreshToken = rotated.Data.RefreshToken }, CancellationToken.None);
        Assert.True(revoke.IsSuccess);

        var afterLogout = await service.RefreshAsync(new RefreshTokenRequest { RefreshToken = rotated.Data.RefreshToken }, CancellationToken.None);
        Assert.False(afterLogout.IsSuccess);
        Assert.Equal(401, afterLogout.StatusCode);
    }

    [Fact]
    public async Task OtpVerification_RejectsExpiredAndEnforcesAttemptLimit()
    {
        var (service, db, emailSender) = CreateHarness("Production");

        await service.RequestOtpAsync(new RequestOtpRequest { Email = "otp@example.com", FullName = "OTP User" }, CancellationToken.None);

        // Incorrect OTP up to attempt limit invalidates OTP
        for (var i = 0; i < 4; i++)
        {
            var wrong = await service.VerifyOtpAsync(new VerifyOtpRequest { Email = "otp@example.com", Otp = "000000" }, CancellationToken.None);
            Assert.False(wrong.IsSuccess);
            Assert.Equal(400, wrong.StatusCode);
        }

        var locked = await service.VerifyOtpAsync(new VerifyOtpRequest { Email = "otp@example.com", Otp = "000000" }, CancellationToken.None);
        Assert.False(locked.IsSuccess);
        Assert.Equal(429, locked.StatusCode);

        // Expired OTP rejected
        await service.RequestOtpAsync(new RequestOtpRequest { Email = "otp@example.com", FullName = "OTP User" }, CancellationToken.None);
        var user = await db.Users.FirstAsync(u => u.Email == "otp@example.com");
        user.OtpExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();

        var expired = await service.VerifyOtpAsync(new VerifyOtpRequest { Email = "otp@example.com", Otp = emailSender.LastOtp! }, CancellationToken.None);
        Assert.False(expired.IsSuccess);
        Assert.Equal(400, expired.StatusCode);
    }

    [Fact]
    public async Task ForgotAndResetPassword_RevokesActiveRefreshTokens()
    {
        var (service, _, emailSender) = CreateHarness("Production");

        await service.RequestOtpAsync(new RequestOtpRequest { Email = "reset@example.com", FullName = "Reset User" }, CancellationToken.None);
        var verify = await service.VerifyOtpAsync(new VerifyOtpRequest { Email = "reset@example.com", Otp = emailSender.LastOtp! }, CancellationToken.None);
        var reg = await service.CompleteRegistrationAsync(new CompleteRegistrationRequest
        {
            Email = "reset@example.com",
            Password = "OldPassword#1",
            TempVerificationToken = verify.Data!.TempVerificationToken
        }, CancellationToken.None);

        var activeRefresh = reg.Data!.RefreshToken;

        var forgot = await service.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "reset@example.com" }, CancellationToken.None);
        Assert.True(forgot.IsSuccess);

        var code = emailSender.LastOtp!;
        var proof = await service.VerifyRecoveryAsync(new VerifyRecoveryRequest
        {
            Email = "reset@example.com", Otp = code
        }, CancellationToken.None);
        Assert.True(proof.IsSuccess);
        Assert.False((await service.VerifyRecoveryAsync(new VerifyRecoveryRequest
        {
            Email = "reset@example.com", Otp = code
        }, CancellationToken.None)).IsSuccess);

        var request = new ResetPasswordRequest
        {
            Email = "reset@example.com", RecoveryToken = proof.Data!.RecoveryToken,
            NewPassword = "NewPassword#2", ConfirmPassword = "NewPassword#2"
        };
        Assert.True((await service.ResetPasswordAsync(request, CancellationToken.None)).IsSuccess);
        Assert.False((await service.ResetPasswordAsync(request, CancellationToken.None)).IsSuccess);
        Assert.False((await service.LoginWithPasswordAsync(new PasswordLoginRequest
        {
            EmailOrUsername = "reset@example.com", Password = "OldPassword#1"
        }, CancellationToken.None)).IsSuccess);

        // Previous refresh token must be revoked after password reset
        var refreshAttempt = await service.RefreshAsync(new RefreshTokenRequest { RefreshToken = activeRefresh }, CancellationToken.None);
        Assert.False(refreshAttempt.IsSuccess);
        Assert.Equal(401, refreshAttempt.StatusCode);

        // New password works
        var login = await service.LoginWithPasswordAsync(new PasswordLoginRequest
        {
            EmailOrUsername = "reset@example.com",
            Password = "NewPassword#2"
        }, CancellationToken.None);
        Assert.True(login.IsSuccess);
    }

    [Fact]
    public async Task ChangePassword_PreservesExactPasswordAndVerifiesCurrentPassword()
    {
        var (service, db, _) = CreateHarness();
        var (hash, salt) = AuthService.HashPassword("original password");
        var user = new UserEntity
        {
            Id = Guid.NewGuid(), Email = "change@example.test", FullName = "Password Tester",
            GoogleSubjectId = "fixture:password-change", PasswordHash = hash, PasswordSalt = salt, IsEmailVerified = true
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var change = new ChangePasswordRequest
        {
            CurrentPassword = "invalid", NewPassword = "  new password  ", ConfirmPassword = "  new password  "
        };
        Assert.False((await service.ChangePasswordAsync(user.Id, change, CancellationToken.None)).IsSuccess);
        change.CurrentPassword = "original password";
        Assert.True((await service.ChangePasswordAsync(user.Id, change, CancellationToken.None)).IsSuccess);
        Assert.False((await service.LoginWithPasswordAsync(new()
        {
            EmailOrUsername = user.Email, Password = "original password"
        }, CancellationToken.None)).IsSuccess);
        Assert.True((await service.LoginWithPasswordAsync(new()
        {
            EmailOrUsername = user.Email, Password = "  new password  "
        }, CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task PasswordRecovery_RejectsExpiredCodesAndDoesNotEmailGoogleOnlyAccounts()
    {
        var (service, db, email) = CreateHarness();
        var (hash, salt) = AuthService.HashPassword("existing password");
        var owner = new UserEntity
        {
            Id = Guid.NewGuid(), Email = "expires@example.test", FullName = "Expiry Tester",
            GoogleSubjectId = "fixture:recovery-expiry", PasswordHash = hash, PasswordSalt = salt, IsEmailVerified = true
        };
        var google = new UserEntity
        {
            Id = Guid.NewGuid(), Email = "google@example.test", FullName = "Google Tester",
            GoogleSubjectId = "fixture:recovery-google", IsEmailVerified = true
        };
        db.Users.AddRange(owner, google);
        await db.SaveChangesAsync();
        Assert.True((await service.ForgotPasswordAsync(new() { Email = google.Email }, CancellationToken.None)).IsSuccess);
        Assert.Null(email.LastOtp);
        Assert.True((await service.ForgotPasswordAsync(new() { Email = owner.Email }, CancellationToken.None)).IsSuccess);
        owner.OtpExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
        Assert.False((await service.VerifyRecoveryAsync(new()
        {
            Email = owner.Email, Otp = email.LastOtp!
        }, CancellationToken.None)).IsSuccess);
        Assert.Null(google.PasswordHash);
    }

    [Fact]
    public void GoogleTokenValidation_EnforcesIssuerAudienceExpiryAndVerifiedEmail()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var allowed = new[] { "client-123.apps.googleusercontent.com" };

        using var validDoc = JsonDocument.Parse("""
        {
          "sub": "google-sub-1",
          "email": "user@gmail.com",
          "email_verified": true,
          "iss": "https://accounts.google.com",
          "aud": "client-123.apps.googleusercontent.com",
          "exp": 1700003600,
          "name": "Google User"
        }
        """);
        Assert.NotNull(AuthService.ParseAndValidateGoogleClaims(validDoc.RootElement, allowed, now));

        using var wrongAudDoc = JsonDocument.Parse("""
        {
          "sub": "google-sub-1",
          "email": "user@gmail.com",
          "email_verified": true,
          "iss": "https://accounts.google.com",
          "aud": "other-client.apps.googleusercontent.com",
          "exp": 1700003600
        }
        """);
        Assert.Null(AuthService.ParseAndValidateGoogleClaims(wrongAudDoc.RootElement, allowed, now));

        using var expiredDoc = JsonDocument.Parse("""
        {
          "sub": "google-sub-1",
          "email": "user@gmail.com",
          "email_verified": true,
          "iss": "https://accounts.google.com",
          "aud": "client-123.apps.googleusercontent.com",
          "exp": 1699999999
        }
        """);
        Assert.Null(AuthService.ParseAndValidateGoogleClaims(expiredDoc.RootElement, allowed, now));
    }

    [Fact]
    public void GenerateAccessToken_ContainsExpectedJwtClaimsAndRole()
    {
        var (service, _, _) = CreateHarness("Production");
        var user = new UserEntity
        {
            Id = Guid.Parse("11111111-2222-3333-4444-555555555555"),
            Email = "admin@example.com",
            FullName = "Test Admin",
            Role = UserRole.Administrator
        };

        var jwt = service.GenerateAccessToken(user);
        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(jwt);

        Assert.Equal("greenart.group", parsed.Issuer);
        Assert.Contains("greenart-clients", parsed.Audiences);
        Assert.Equal("11111111-2222-3333-4444-555555555555", parsed.Subject);
        Assert.Equal("Administrator", parsed.Claims.First(c => c.Type == "role").Value);
    }

    private sealed class CapturingEmailSender : IEmailSender
    {
        public bool AcceptEmail { get; set; } = true;
        public string? LastOtp { get; private set; }
        public Task<bool> SendOtpEmailAsync(string toEmail, string fullName, string otpCode, CancellationToken cancellationToken)
        {
            LastOtp = otpCode;
            return Task.FromResult(AcceptEmail);
        }
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request);
    }

    private sealed class NoOpHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private sealed class FakeHostEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Greenart.Api";
        public string ContentRootPath { get; set; } = ".";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
