using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Payments;
using Greenart.Api.Services.Memberships;
using Greenart.Api.Services.Valuation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Greenart.Api.Tests;

[Collection("PostgreSQL usage settings")]
public sealed class ValuationUsageTests
{
    [Fact]
    public async Task PostgreSqlQuota_MembershipLoadsForCustomer()
    {
        using var provider = CreateProvider(out _, out _, approved: false);
        if (provider == null) return;
        var id = await AddUserAsync(provider);
        using var scope = provider.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<MembershipService>();
        var result = System.Text.Json.JsonSerializer.SerializeToElement(await service.Details(id, default));
        Assert.Equal(id, result.GetProperty("member").GetProperty("UserId").GetGuid());
        Assert.Equal("Free", result.GetProperty("member").GetProperty("Tier").GetString());
        Assert.False(result.GetProperty("features").GetProperty("brokerCard").GetBoolean());
        Assert.Equal(3, result.GetProperty("plans").GetProperty("free").GetProperty("dailyLimit").GetInt32());
    }

    [Fact]
    public async Task PostgreSqlQuota_EnforcesConcurrentReservationsAndMidnightReset()
    {
        using var provider = CreateProvider(out var clock, out _, approved: false);
        if (provider is null) return;
        var user = await AddUserAsync(provider);
        var requests = Enumerable.Range(0, 10).Select(_ => Request()).ToArray();
        var reservations = await Task.WhenAll(requests.Select(request => InScope(provider,
            service => service.ReserveAsync(user, request, CancellationToken.None))));
        var held = reservations.Where(result => result.LeaseId.HasValue).ToArray();
        Assert.Equal(3, held.Length);
        Assert.Equal(7, reservations.Count(reservation => reservation.Error == "DailyValuationLimit"));

        var supported = SupportedOutcome();
        Assert.True(await InScope(provider, service => service.FinishAsync(user, held[0], supported, CancellationToken.None)));
        Assert.True(await InScope(provider, service => service.FinishAsync(user, held[1], supported, CancellationToken.None)));
        Assert.True(await InScope(provider, service => service.FinishAsync(user, held[2], null, CancellationToken.None)));
        var retry = await InScope(provider, service => service.ReserveAsync(user, requests.First(row => row.IdempotencyKey == held[2].RequestId),
            CancellationToken.None));
        Assert.NotNull(retry.LeaseId);
        Assert.True(await InScope(provider, service => service.FinishAsync(user, retry, supported, CancellationToken.None)));

        var replay = await InScope(provider, service => service.ReserveAsync(user, requests.First(row => row.IdempotencyKey == held[0].RequestId),
            CancellationToken.None));
        Assert.True(replay.Replay);
        Assert.Equal(3, (await InScope(provider, service => service.GetUsageAsync(user, CancellationToken.None))).FreeUsed);
        clock.Now += TimeSpan.FromMinutes(2);
        Assert.Equal(3, (await InScope(provider, service => service.GetUsageAsync(user, CancellationToken.None))).FreeRemaining);

        var abandoned = await InScope(provider, service => service.ReserveAsync(user, Request(), CancellationToken.None));
        clock.Now += TimeSpan.FromMinutes(9);
        Assert.False(await InScope(provider, service => service.FinishAsync(user, abandoned, supported, CancellationToken.None)));
        Assert.Equal(3, (await InScope(provider, service => service.GetUsageAsync(user, CancellationToken.None))).FreeRemaining);
    }

    [Fact]
    public async Task MockStoreProof_GrantsOnceAndRemovesRefundedAccess()
    {
        using var provider = CreateProvider(out var clock, out var store, approved: true);
        if (provider is null) return;
        var user = await AddUserAsync(provider);
        var other = await AddUserAsync(provider);
        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
            var settings = await db.ValuationUsageSettings.SingleAsync();
            settings.Enabled = true;
            settings.AndroidProduct = "greenart_fixture_day_pass";
            settings.PaidAllowance = 5;
            settings.DailyPaidCap = 5;
            await db.SaveChangesAsync();
        }

        var product = "greenart_fixture_day_pass";
        var reference = Guid.NewGuid().ToString("N");
        var checkout = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            using var scope = provider.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ValuationPaymentService>()
                .StartCheckoutAsync(user, "android", product, CancellationToken.None);
        }));
        Assert.Single(checkout, hold => hold.HasValue);
        store.Result = new(user, "Pending", clock.Now, null, null, false);
        Assert.Equal("Pending", (await Verify(provider, user, product, reference))?.State);
        Assert.Equal(0, (await InScope(provider, service => service.GetUsageAsync(user, CancellationToken.None))).PaidRemaining);

        store.Result = new(user, "Verified", clock.Now, 4900, "INR", false);
        Assert.Null(await Verify(provider, other, product, reference));
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Verify(provider, user, product, reference)));
        Assert.All(concurrent, row => Assert.Equal("Verified", row?.State));
        Assert.Single(concurrent.Select(row => row!.Id).Distinct());
        Assert.Equal(5, (await InScope(provider, service => service.GetUsageAsync(user, CancellationToken.None))).PaidRemaining);
        store.Result = new(user, "Refunded", clock.Now, null, null, false);
        Assert.Equal("Refunded", (await Verify(provider, user, product, reference))?.State);
        Assert.Equal(0, (await InScope(provider, service => service.GetUsageAsync(user, CancellationToken.None))).PaidRemaining);
        store.Result = new(user, "Verified", clock.Now, 4900, "INR", false);
        Assert.Equal("Refunded", (await Verify(provider, user, product, reference))?.State);
    }

    private static ServiceProvider? CreateProvider(out TestClock clock, out FakeStore store, bool approved)
    {
        clock = new();
        store = new();
        var connection = Environment.GetEnvironmentVariable("GREENART_TEST_CACHE_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return null;
        var services = new ServiceCollection();
        services.AddDbContext<GreenartDbContext>(options => options.UseNpgsql(connection, npgsql => npgsql.UseNetTopologySuite()));
        services.AddDataProtection();
        services.AddMemoryCache();
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<IStorePurchaseVerifier>(store);
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["VALUATION_CHECKOUT_APPROVED"] = approved ? "true" : "false" }).Build());
        services.AddSingleton(new MembershipPolicy(false));
        services.AddScoped<MembershipAccessService>();
        services.AddScoped<MembershipAuditService>();
        services.AddScoped<MembershipService>();
        services.AddScoped<ValuationUsageService>();
        services.AddScoped<ValuationPaymentService>();
        return services.BuildServiceProvider();
    }

    private static async Task<Guid> AddUserAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
        var id = Guid.NewGuid();
        db.Users.Add(new UserEntity
        {
            Id = id, Email = $"usage-{id:N}@example.test", GoogleSubjectId = $"fixture:{id:N}",
            FullName = "Isolated usage fixture", IsEmailVerified = true, CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return id;
    }

    private static AreaMarketEstimateRequest Request() => new()
        { IdempotencyKey = Guid.NewGuid(), Latitude = 11.21, Longitude = 77.34 };

    private static ValuationExecutionOutcome SupportedOutcome() =>
        new(true, 200, new() { Categories = [new() { Status = "Available", Central = new() { PerCent = 100 } }] }, null, null);

    private static async Task<T> InScope<T>(ServiceProvider provider, Func<ValuationUsageService, Task<T>> action)
    {
        using var scope = provider.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<ValuationUsageService>());
    }

    private static async Task<DayPassView?> Verify(ServiceProvider provider, Guid user, string product, string reference)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ValuationPaymentService>()
            .VerifyAsync(user, "android", product, reference, CancellationToken.None);
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 10, 18, 29, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeStore : IStorePurchaseVerifier
    {
        public VerifiedStorePurchase? Result { get; set; }
        public bool IsConfigured(string provider) => provider == "android";
        public Task<VerifiedStorePurchase?> VerifyAsync(string provider, string product, string reference, CancellationToken ct) =>
            Task.FromResult(Result);
        public Task FinishAsync(string provider, string product, string reference, CancellationToken ct) => Task.CompletedTask;
    }
}
