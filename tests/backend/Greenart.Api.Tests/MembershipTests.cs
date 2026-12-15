using System.Security.Claims;
using Greenart.Api.Controllers;
using Greenart.Api.Data;
using Greenart.Api.Services.Memberships;
using Greenart.Api.Services.Payments;
using Greenart.Api.Services.Valuation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Greenart.Api.Tests;

public sealed partial class PremiumTests
{
    [Fact]
    public void MembershipRoutesAreRoleScoped()
    {
        Assert.Equal("AdministratorPolicy",Assert.Single(typeof(AdminMembershipsController)
            .GetCustomAttributes(typeof(AuthorizeAttribute),true).Cast<AuthorizeAttribute>()).Policy);
        Assert.Equal("CustomerPolicy",Assert.Single(typeof(MembershipsController)
            .GetCustomAttributes(typeof(AuthorizeAttribute),true).Cast<AuthorizeAttribute>()).Policy);
        Assert.DoesNotContain(typeof(MembershipsController).GetMethods(),m=>m.GetCustomAttributes(typeof(HttpPostAttribute),true).Any());
    }

    [TavilyValuationIntegrationTests.PostgresCacheFact]
    public async Task Membership_DefaultDevelopmentExpiryAndProductionIsolation()
    {
        var clock = new TestClock();
        var services = new ServiceCollection();
        services.AddDbContext<GreenartDbContext>(o=>o.UseNpgsql(Environment.GetEnvironmentVariable("GREENART_TEST_CACHE_CONNECTION"),n=>n.UseNetTopologySuite()));
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton(new MembershipPolicy(true));
        services.AddSingleton<IStorePurchaseVerifier>(new FakePlay());
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddMemoryCache();
        services.AddScoped<MembershipAccessService>();
        services.AddScoped<MembershipService>();
        services.AddScoped<MembershipAuditService>();
        services.AddScoped<ValuationUsageService>();
        using var provider=services.BuildServiceProvider();
        using var scope=provider.CreateScope();
        var sp=scope.ServiceProvider;
        var db=sp.GetRequiredService<GreenartDbContext>();
        var id=AddUser(db);
        var former=AddUser(db);
        await db.SaveChangesAsync();
        db.PremiumSubscriptions.Add(new() {
            Reference=Guid.NewGuid().ToString(), UserId=former, State="Active",
            StartsAt=clock.Now.AddDays(-1), ExpiresAt=clock.Now, UpdatedAt=clock.Now
        });
        var admin=AddUser(db);
        db.Users.Local.Single(x=>x.Id==admin).Role=Greenart.Api.Models.UserRole.Administrator;
        await db.SaveChangesAsync();
        var usage=sp.GetRequiredService<ValuationUsageService>();
        var service=sp.GetRequiredService<MembershipService>();
        var audit=sp.GetRequiredService<MembershipAuditService>();
        var access=sp.GetRequiredService<MembershipAccessService>();
        var prod=new MembershipAccessService(db,new(false));
        var controller=new AdminMembershipsController(service,access,audit,new(true),clock) {
            ControllerContext=new(){HttpContext=new DefaultHttpContext { User=new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier,admin.ToString())],"test")) }}};
        var plans=await service.Settings(default);
        Assert.Equal("Expired",(await prod.Find(former,clock.Now,default))!.Status);
        Assert.Null(await prod.EffectiveExpiry(former,clock.Now,default));
        db.PremiumSubscriptions.Remove(db.PremiumSubscriptions.Local.Single(x=>x.UserId==former));
        await db.SaveChangesAsync();
        Assert.Equal("Free",(await access.Find(id,clock.Now,default))!.Tier);
        Assert.False(await new MembershipService(db,prod,new(false),audit,usage,clock).Simulate(admin,id,new("Active",null),default));
        try
        {
            Assert.True(await service.Configure(admin,plans with { BrokerCardsEnabled=true, ExtraSearchesEnabled=true },default));
            Assert.False(await service.Configure(admin,plans,default));
            Assert.True(await service.Simulate(admin,id,new("Active",null),default));
            Assert.True((await access.Find(id,clock.Now,default))!.Premium);
            Assert.False((await prod.Find(id,clock.Now,default))!.Premium);
            Assert.Equal(plans.FreeAllowance+plans.PremiumAdditionalAllowance,(await usage.GetUsageAsync(id,default)).FreeRemaining);
            var listing=Assert.IsType<OkObjectResult>(await controller.Users(default,id.ToString(),"Premium","Active","usage",true));
            Assert.Contains(id.ToString(),System.Text.Json.JsonSerializer.Serialize(listing.Value));
            Assert.IsType<OkObjectResult>(await controller.Summary(default));
            Assert.NotNull(await service.Details(id,default));
            var broker=new PremiumController(sp,usage,clock,sp.GetRequiredService<IConfiguration>()) {
                ControllerContext=new(){HttpContext=new DefaultHttpContext { User=new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier,id.ToString())],"test")) }}};
            var card=new BrokerCardInput("Example agent","Example agency","Test district",null,null,null,false);
            Assert.IsType<OkObjectResult>(await broker.SaveCard(card,default));
            Assert.True(await service.Simulate(admin,id,new("Active",clock.Now.AddMinutes(1)),default));
            clock.Now=clock.Now.AddMinutes(1);
            Assert.Equal("Expired",(await access.Find(id,clock.Now,default))!.Status);
            Assert.Null(await access.EffectiveExpiry(id,clock.Now,default));
            Assert.IsType<ForbidResult>(await broker.SaveCard(card,default));
            Assert.Equal(plans.FreeAllowance,(await usage.GetUsageAsync(id,default)).FreeRemaining);
            foreach(var state in new[]{"Expired","Revoked","Free"})
            {
                Assert.True(await service.Simulate(admin,id,new(state,null),default));
                Assert.False((await access.Find(id,clock.Now,default))!.Premium);
            }
            Assert.Equal(5,await audit.Events(id).CountAsync(x=>x.Source=="Development" && x.ActorId==admin));
        }
        finally
        {
            await service.Configure(admin,plans with {Revision=(await service.Settings(default)).Revision},default);
        }
    }
}
