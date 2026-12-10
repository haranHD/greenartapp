using System.Security.Claims;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Authorization;

internal sealed class ActiveValuationAccountRequirement : IAuthorizationRequirement;

internal sealed class ActiveValuationAccountHandler(IServiceProvider services)
    : AuthorizationHandler<ActiveValuationAccountRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, ActiveValuationAccountRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                context.User.FindFirstValue("sub"), out var userId) ||
            services.GetService<GreenartDbContext>() is not { } db)
            return;

        var cancellationToken = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
        if (await db.Users.AnyAsync(user => user.Id == userId && user.AccountStatus == AccountStatus.Active, cancellationToken))
            context.Succeed(requirement);
    }
}
