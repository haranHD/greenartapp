using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Greenart.Api.Authorization;
using Greenart.Api.Configuration;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Controllers;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Admin;
using Greenart.Api.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Greenart.Api.Tests;

public sealed class AdminAuthSecurityTests
{
    private static GreenartDbContext CreateDb(string name)
    {
        var opts = new DbContextOptionsBuilder<GreenartDbContext>()
            .UseInMemoryDatabase(name)
            .Options;
        return new GreenartDbContext(opts);
    }

    private static AuthOptions CreateAuthOptions() => new()
    {
        JwtIssuer = "greenart.group",
        JwtAudience = "greenart-clients",
        JwtSecretKey = "super-secret-test-signing-key-at-least-32-chars!"
    };

    private static AdminAuthController CreateController(
        GreenartDbContext db,
        IAdminSecurityAuditStore auditStore,
        HttpContext? httpContext = null)
    {
        var controller = new AdminAuthController(
            db,
            CreateAuthOptions(),
            auditStore,
            NullLogger<AdminAuthController>.Instance);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext ?? new DefaultHttpContext()
        };
        return controller;
    }

    [Fact]
    public async Task AdminLogin_AllowsActiveAdmin_AndRejectsCustomerAndDisabledAdmin()
    {
        using var db = CreateDb(nameof(AdminLogin_AllowsActiveAdmin_AndRejectsCustomerAndDisabledAdmin));
        var (hash, salt) = AuthService.HashPassword("StrongAdminPass!99");
        var admin = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = "admin@greenart.test",
            FullName = "Root Admin",
            GoogleSubjectId = "local:admin1",
            Role = UserRole.Administrator,
            AccountStatus = AccountStatus.Active,
            IsEmailVerified = true,
            PasswordHash = hash,
            PasswordSalt = salt,
            CreatedAtUtc = DateTime.UtcNow
        };
        var customer = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = "customer@greenart.test",
            FullName = "Normal Customer",
            GoogleSubjectId = "local:cust1",
            Role = UserRole.Customer,
            AccountStatus = AccountStatus.Active,
            IsEmailVerified = true,
            PasswordHash = hash,
            PasswordSalt = salt,
            CreatedAtUtc = DateTime.UtcNow
        };
        var disabledAdmin = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = "disabled@greenart.test",
            FullName = "Disabled Admin",
            GoogleSubjectId = "local:dis1",
            Role = UserRole.Administrator,
            AccountStatus = AccountStatus.Suspended,
            IsEmailVerified = true,
            PasswordHash = hash,
            PasswordSalt = salt,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.Users.AddRange(admin, customer, disabledAdmin);
        await db.SaveChangesAsync();

        var audit = new AdminSecurityAuditStore();
        var controller = CreateController(db, audit);

        // Customer cannot log in as admin
        var custResult = await controller.Login(new AdminLoginRequest { Email = customer.Email, Password = "StrongAdminPass!99" }, CancellationToken.None);
        Assert.IsType<UnauthorizedObjectResult>(custResult);

        // Disabled admin cannot log in
        var disResult = await controller.Login(new AdminLoginRequest { Email = disabledAdmin.Email, Password = "StrongAdminPass!99" }, CancellationToken.None);
        Assert.IsType<UnauthorizedObjectResult>(disResult);

        // Wrong password rejected
        var badPwdResult = await controller.Login(new AdminLoginRequest { Email = admin.Email, Password = "WrongPassword123!" }, CancellationToken.None);
        Assert.IsType<UnauthorizedObjectResult>(badPwdResult);

        // Active admin succeeds and sets HttpOnly cookie
        var okResult = await controller.Login(new AdminLoginRequest { Email = admin.Email, Password = "StrongAdminPass!99" }, CancellationToken.None);
        var okObj = Assert.IsType<OkObjectResult>(okResult);
        var payload = Assert.IsType<AdminLoginResponse>(okObj.Value);
        Assert.False(string.IsNullOrWhiteSpace(payload.AccessToken));
        Assert.Equal("Administrator", payload.Admin.Role);
        Assert.Contains("greenart_admin_refresh=", controller.Response.Headers.SetCookie.ToString());
        Assert.Contains("httponly", controller.Response.Headers.SetCookie.ToString().ToLowerInvariant());
    }

    [Fact]
    public async Task ActiveAdministratorHandler_RejectsDisabledAdminEvenWithValidRoleClaim()
    {
        var dbName = nameof(ActiveAdministratorHandler_RejectsDisabledAdminEvenWithValidRoleClaim);
        var services = new ServiceCollection();
        services.AddDbContext<GreenartDbContext>(o => o.UseInMemoryDatabase(dbName));
        var sp = services.BuildServiceProvider();

        var adminId = Guid.NewGuid();
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
            db.Users.Add(new UserEntity
            {
                Id = adminId,
                Email = "revoked@greenart.test",
                FullName = "Revoked Admin",
                GoogleSubjectId = "local:rev1",
                Role = UserRole.Administrator,
                AccountStatus = AccountStatus.Deactivated,
                IsEmailVerified = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var handler = new ActiveAdministratorHandler(
            sp.GetRequiredService<IServiceScopeFactory>(),
            new AdminSecurityAuditStore(),
            NullLogger<ActiveAdministratorHandler>.Instance);

        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, adminId.ToString()),
            new Claim(JwtRegisteredClaimNames.Sub, adminId.ToString()),
            new Claim(ClaimTypes.Role, "Administrator")
        }, "Bearer"));

        var req = new ActiveAdministratorRequirement();
        var ctx = new AuthorizationHandlerContext(new[] { req }, principal, null);
        await handler.HandleAsync(ctx);

        Assert.False(ctx.HasSucceeded);
        Assert.True(ctx.HasFailed);
    }
}
