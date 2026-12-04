using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Authorization;

public sealed class ActiveAdministratorRequirement : IAuthorizationRequirement;

public sealed class ActiveAdministratorHandler(
    IServiceScopeFactory scopeFactory,
    IAdminSecurityAuditStore securityAuditStore,
    ILogger<ActiveAdministratorHandler> logger) : AuthorizationHandler<ActiveAdministratorRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ActiveAdministratorRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var rawId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? context.User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(rawId, out var userId))
        {
            return;
        }

        if (!context.User.IsInRole(nameof(UserRole.Administrator)))
        {
            securityAuditStore.Record(
                "RestrictedAccessAttempt",
                "Authenticated non-administrator user attempted to access an admin endpoint.",
                actorUserId: userId);
            logger.LogWarning("Restricted admin access attempt by non-admin user {UserId}", userId);
            context.Fail();
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.Role, u.AccountStatus })
            .FirstOrDefaultAsync();

        if (user is null || user.Role != UserRole.Administrator || user.AccountStatus != AccountStatus.Active)
        {
            securityAuditStore.Record(
                "RestrictedAccessAttempt",
                "Inactive or revoked administrator token rejected.",
                actorUserId: userId);
            logger.LogWarning("Rejected admin access for inactive/revoked user {UserId}", userId);
            context.Fail();
            return;
        }

        context.Succeed(requirement);
    }
}
