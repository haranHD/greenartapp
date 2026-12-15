using System.Security.Claims;
using Greenart.Api.Services.Memberships;
using Greenart.Api.Services.Valuation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Controllers;

[ApiController, Route("api/v1/memberships"), Authorize(Policy="CustomerPolicy")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class MembershipsController(MembershipService service, MembershipAccessService access,
    MembershipAuditService audit, ValuationUsageService usage, TimeProvider clock) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);

    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct) =>
        await service.Details(Actor,ct) is { } data ? Ok(data) : NotFound();

    [HttpGet("plans")]
    public Task<object> Plans(CancellationToken ct) => service.Plans(ct);

    [HttpGet("features")]
    public async Task<IActionResult> Features(CancellationToken ct)
    {
        var member=await access.Find(Actor,clock.GetUtcNow(),ct);
        return member == null ? NotFound() : Ok(FeaturePermissionService.Permissions(await usage.SettingsAsync(ct),member.Premium));
    }

    [HttpGet("history")]
    public async Task<IActionResult> History(CancellationToken ct, int page=1) =>
        Ok(await audit.Events(Actor).Select(e=>new { e.Source,e.Action,e.RecordedAt,e.Detail })
            .Skip((Math.Clamp(page,1,1000000)-1)*50).Take(50).ToListAsync(ct));
}

[ApiController, Route("api/v1/admin/memberships"), Authorize(Policy="AdministratorPolicy")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class AdminMembershipsController(MembershipService service, MembershipAccessService access,
    MembershipAuditService audit, MembershipPolicy policy, TimeProvider clock) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);

    [HttpGet("summary")]
    public async Task<IActionResult> Summary(CancellationToken ct)
    {
        var groups=await access.Accounts(clock.GetUtcNow()).GroupBy(x=>new { x.Tier,x.Status })
            .Select(g=>new { g.Key.Tier,g.Key.Status, Count=g.Count() }).ToListAsync(ct);
        var total=groups.Sum(g=>g.Count);
        var premium=groups.Where(g=>g.Tier=="Premium" && g.Status=="Active").Sum(g=>g.Count);
        var expired=groups.Where(g=>g.Tier=="Premium" && g.Status=="Expired").Sum(g=>g.Count);
        return Ok(new { total,free=total-premium,premium,expired,conversion=total==0?0:Math.Round(100m*premium/total,2),simulation=policy.Development });
    }

    [HttpGet("users")]
    public async Task<IActionResult> Users(CancellationToken ct, string? q=null, string? tier=null, string? status=null,
        string sort="name", bool descending=false, int page=1, int size=20)
    {
        var query=access.Accounts(clock.GetUtcNow());
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term=q.Trim().ToLowerInvariant();
            query=query.Where(x=>x.FullName.ToLower().Contains(term) || x.Email.ToLower().Contains(term) ||
                (x.Phone!=null && x.Phone.Contains(term)) || x.UserId.ToString().Contains(term));
        }
        if (tier=="Free") query=query.Where(x=>x.Tier=="Free" || x.Status!="Active");
        else if (tier=="Premium") query=query.Where(x=>x.Tier=="Premium");
        if (!string.IsNullOrWhiteSpace(status)) query=query.Where(x=>x.Status==status);
        var ordered=sort switch {
            "activation"=>descending?query.OrderByDescending(x=>x.ActivatedAt):query.OrderBy(x=>x.ActivatedAt),
            "expiry"=>descending?query.OrderByDescending(x=>x.ExpiresAt):query.OrderBy(x=>x.ExpiresAt),
            "usage"=>descending?query.OrderByDescending(x=>x.Searches):query.OrderBy(x=>x.Searches),
            _=>descending?query.OrderByDescending(x=>x.FullName):query.OrderBy(x=>x.FullName)
        };
        page=Math.Clamp(page,1,1000000);
        size=Math.Clamp(size,1,100);
        return Ok(new { total=await query.CountAsync(ct),page,size,items=await ordered.ThenBy(x=>x.UserId).Skip((page-1)*size).Take(size).ToListAsync(ct) });
    }

    [HttpGet("users/{id:guid}")]
    public async Task<IActionResult> Details(Guid id,CancellationToken ct) =>
        await service.Details(id,ct) is { } data ? Ok(data) : NotFound();

    [HttpGet("plans")]
    public Task<PlanSettings> Plans(CancellationToken ct) => service.Settings(ct);

    [HttpPut("plans"), EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> Configure(PlanSettings input,CancellationToken ct)
    {
        if (input.FreeAllowance is <0 or >30 || input.PremiumAdditionalAllowance is <0 or >30 ||
            input.Model is not ("Undecided" or "Recurring" or "Lifetime")) return BadRequest();
        return await service.Configure(Actor,input,ct) ? Ok(await service.Settings(ct)) : Conflict(new {error="Settings changed. Reload and try again."});
    }

    [HttpGet("history")]
    public async Task<IActionResult> History(CancellationToken ct,Guid? userId=null,int page=1) =>
        Ok(await audit.Events(userId).Skip((Math.Clamp(page,1,1000000)-1)*50).Take(50).ToListAsync(ct));

    [HttpPost("users/{id:guid}/simulate"), EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> Simulate(Guid id,Simulation input,CancellationToken ct)
    {
        if (!policy.Development) return NotFound();
        return await service.Simulate(Actor,id,input,ct) ? Ok(await service.Details(id,ct)) : Conflict(new {error="Check the account and expiry. Provider memberships cannot be overwritten."});
    }
}

// Omit the development action from endpoint discovery and routing in all other environments.
internal sealed class MembershipRoutes(bool enabled) : Microsoft.AspNetCore.Mvc.ApplicationModels.IApplicationModelConvention
{
    public void Apply(Microsoft.AspNetCore.Mvc.ApplicationModels.ApplicationModel application)
    {
        if (enabled) return;
        foreach (var controller in application.Controllers.Where(c=>c.ControllerType.AsType()==typeof(AdminMembershipsController)))
        {
            var simulation=controller.Actions.FirstOrDefault(a=>a.ActionMethod.Name==nameof(AdminMembershipsController.Simulate));
            if (simulation!=null) controller.Actions.Remove(simulation);
        }
    }
}
