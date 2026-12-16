using System.Security.Claims;
using System.Text.Json;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Controllers;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Payments;
using Greenart.Api.Services.Valuation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Greenart.Api.Tests;

[Collection("PostgreSQL usage settings")]
public sealed partial class PremiumTests
{
    private const string Product = "premium_monthly_499";
    private const string Token = "isolated-play-test-token";

    [Theory]
    [InlineData("ACTIVE", "Active")]
    [InlineData("CANCELED", "Cancelled")]
    [InlineData("IN_GRACE_PERIOD", "Grace")]
    [InlineData("ON_HOLD", "Hold")]
    [InlineData("PAUSED", "Paused")]
    [InlineData("PENDING", "Pending")]
    [InlineData("PENDING_PURCHASE_CANCELED", "Revoked")]
    [InlineData("EXPIRED", "Expired")]
    public void PlayParser_RecognizesAuthoritativeStatesAndRejectsUnapprovedProducts(string provider, string expected)
    {
        var user = Guid.NewGuid();
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            subscriptionState = $"SUBSCRIPTION_STATE_{provider}",
            startTime = "2026-12-01T00:00:00Z",
            acknowledgementState = "ACKNOWLEDGEMENT_STATE_PENDING",
            externalAccountIdentifiers = new { obfuscatedExternalAccountId = user },
            lineItems = new[] { new { productId = Product, expiryTime = "2027-01-01T00:00:00Z",
                autoRenewingPlan = new { autoRenewEnabled = true }, latestSuccessfulOrderId = "fixture-order" } }
        }));
        var result = Assert.IsType<VerifiedSubscription>(StorePurchaseVerifier.ParseSubscription(json.RootElement, Product, false));
        Assert.Equal(expected, result.State);
        Assert.Equal(user, result.UserId);
        Assert.Equal(expected is "Active" or "Grace" or "Cancelled", result.NeedsAcknowledgement);
        Assert.Null(StorePurchaseVerifier.ParseSubscription(json.RootElement, "unapproved_sku", false));
    }

    [Fact]
    public void PlayOrders_ReadsInrAndRefundStateWithoutInventingRevenue()
    {
        using var paid = JsonDocument.Parse("""{"state":"PROCESSED","total":{"currencyCode":"INR","units":"499","nanos":500000000}}""");
        Assert.Equal(new VerifiedSubscriptionOrder("PROCESSED", 49950, "INR"),
            StorePurchaseVerifier.ParseSubscriptionOrder(paid.RootElement));
        using var refund = JsonDocument.Parse("""{"state":"REFUNDED"}""");
        Assert.Equal(new VerifiedSubscriptionOrder("REFUNDED", null, null),
            StorePurchaseVerifier.ParseSubscriptionOrder(refund.RootElement));
        using var pending = JsonDocument.Parse("""{"state":"PENDING_REFUND"}""");
        Assert.Null(StorePurchaseVerifier.ParseSubscriptionOrder(pending.RootElement));
    }

    [TavilyValuationIntegrationTests.PostgresCacheFact]
    public async Task PostgreSql_PremiumLifecyclePreservesUsageAndRestrictsBrokerCards()
    {
        var connection = Environment.GetEnvironmentVariable("GREENART_TEST_CACHE_CONNECTION")!;
        var clock = new TestClock();
        var store = new FakePlay();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PLAY_PREMIUM_PRODUCT"] = Product,
            ["PREMIUM_CHECKOUT_APPROVED"] = "true",
            ["BROKER_CARD_PUBLIC_ORIGIN"] = "https://broker.example.invalid",
        }).Build();
        var services = new ServiceCollection();
        services.AddDbContext<GreenartDbContext>(options => options.UseNpgsql(connection, npgsql => npgsql.UseNetTopologySuite()));
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<IPlaySubscriptionVerifier>(store);
        services.AddSingleton<IStorePurchaseVerifier>(store);
        services.AddMemoryCache();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddScoped<PremiumSubscriptionService>();
        services.AddScoped<ValuationUsageService>();
        using var provider = services.BuildServiceProvider();
        Guid user;
        Guid other;
        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
            var settings = await db.ValuationUsageSettings.SingleAsync();
            settings.FreeAllowance = 3;
            settings.PremiumEnabled = true;
            settings.PremiumCheckoutEnabled = true;
            settings.PremiumAdditionalAllowance = 5;
            settings.BrokerCardsEnabled = true;
            user = AddUser(db);
            other = AddUser(db);
            await db.SaveChangesAsync();
        }

        try
        {
            var request = new AreaMarketEstimateRequest { IdempotencyKey = Guid.NewGuid(), Latitude = 11, Longitude = 77 };
            using (var scope = provider.CreateScope())
            {
                var usage = scope.ServiceProvider.GetRequiredService<ValuationUsageService>();
                var reservation = await usage.ReserveAsync(user, request, default);
                Assert.True(await usage.FinishAsync(user, reservation, new(true, 200, new()
                {
                    Categories = [new() { Status = "Available", Central = new() { PerCent = 100 } }]
                }, null, null), default));
            }
            var checkout = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
            {
                using var scope = provider.CreateScope();
                return await scope.ServiceProvider.GetRequiredService<PremiumSubscriptionService>().StartCheckoutAsync(user, default);
            }));
            Assert.Single(checkout, hold => hold.HasValue);
            store.Purchase = new(user, Product, "Pending", null, null, null, true, false, null);
            Assert.Equal("Pending", (await Verify(user))!.State);
            Assert.Equal(2, (await ReadUsage()).FreeRemaining);
            Assert.Null(await Verify(other));
            store.Purchase = store.Purchase with { State = "Active", StartsAt = clock.Now, ExpiresAt = clock.Now.AddDays(30),
                OrderReference = "fixture-order", NeedsAcknowledgement = true, Order = new("PROCESSED", 49900, "INR") };
            Assert.Equal("Active", (await Verify(user))!.State);
            Assert.Equal(7, (await ReadUsage()).FreeRemaining);
            await Verify(user);
            using (var scope = provider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
                var reference = await db.PremiumSubscriptions.Where(row => row.UserId == user).Select(row => row.Reference).SingleAsync();
                Assert.Equal(2, await db.PremiumSubscriptionEvents.CountAsync(row => row.Reference == reference));
                Assert.Equal(49900L, (await db.PremiumSubscriptionOrders.SingleAsync(row => row.Reference == reference)).AmountMinor);
                var adminResult = Assert.IsType<OkObjectResult>(
                    await Controller(scope, other).Admin("Fixture", "Active", 1, default));
                var adminPayload = JsonSerializer.SerializeToElement(adminResult.Value);
                Assert.Single(adminPayload.GetProperty("subscriptions").EnumerateArray());
                Assert.Equal(49900L, adminPayload.GetProperty("revenue")[0].GetProperty("amountMinor").GetInt64());

                var history = new ValuationMonetizationController(scope.ServiceProvider,
                    scope.ServiceProvider.GetRequiredService<ValuationUsageService>(), clock)
                {
                    ControllerContext = Controller(scope, user).ControllerContext
                };
                var ownOrders = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await history.History(default)).Value);
                Assert.Single(ownOrders.GetProperty("subscriptionItems").EnumerateArray());
                history.ControllerContext = Controller(scope, other).ControllerContext;
                var otherOrders = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await history.History(default)).Value);
                Assert.Empty(otherOrders.GetProperty("subscriptionItems").EnumerateArray());
            }

            var attempts = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
            {
                using var scope = provider.CreateScope();
                return await scope.ServiceProvider.GetRequiredService<ValuationUsageService>().ReserveAsync(user,
                    new() { IdempotencyKey = Guid.NewGuid(), Latitude = 11, Longitude = 77 }, default);
            }));
            Assert.Equal(7, attempts.Count(result => result.LeaseId.HasValue));
            Assert.Single(attempts, result => result.Error == "DailyValuationLimit");

            var payload = new BrokerCardInput("Fixture Broker", "Fixture Agency", "Erode", "Public description", null, "+91 1111111111", false);
            Guid brokerId;
            using (var scope = provider.CreateScope())
            {
                var card = await Controller(scope, user).SaveCard(payload, default);
                var publicData = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(card).Value);
                brokerId = publicData.GetProperty("BrokerId").GetGuid();
                Assert.False(publicData.TryGetProperty("UserId", out _));
                Assert.Equal(JsonValueKind.Null, publicData.GetProperty("PublicPhone").ValueKind);
                Assert.Equal($"https://broker.example.invalid/?broker={brokerId:D}", publicData.GetProperty("publicUrl").GetString());
                Assert.IsType<ForbidResult>(await Controller(scope, other).SaveCard(payload, default));
                Assert.IsType<OkObjectResult>(await Controller(scope, other).PublicCard(brokerId, default));
            }

            store.Purchase = store.Purchase with { State = "Cancelled", AutoRenews = false };
            Assert.Equal("Cancelled", (await Verify(user))!.State);
            Assert.NotNull((await ReadUsage()).PremiumExpiresAt);
            store.Purchase = store.Purchase with { State = "Active", ExpiresAt = clock.Now.AddDays(60), OrderReference = "renewal-order" };
            await Verify(user);
            Assert.Equal(store.Purchase.ExpiresAt, (await ReadUsage()).PremiumExpiresAt);
            store.Purchase = store.Purchase with { State = "Hold" };
            await Verify(user);
            Assert.Null((await ReadUsage()).PremiumExpiresAt);
            store.Purchase = store.Purchase with { State = "Grace" };
            await Verify(user);
            Assert.NotNull((await ReadUsage()).PremiumExpiresAt);

            using (var scope = provider.CreateScope())
            {
                var admin = Controller(scope, other);
                Assert.IsType<OkObjectResult>(await admin.ModerateCard(brokerId, new(true), default));
                Assert.IsType<NotFoundResult>(await admin.PublicCard(brokerId, default));
                Assert.IsType<OkObjectResult>(await admin.ModerateCard(brokerId, new(false), default));
            }
            clock.Now = clock.Now.AddMinutes(2);
            Assert.Equal(8, (await ReadUsage()).FreeRemaining);
            store.Purchase = store.Purchase with { State = "Revoked", Order = new("REFUNDED", null, null) };
            await Verify(user);
            Assert.Equal(3, (await ReadUsage()).FreeRemaining);
            using (var scope = provider.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
                Assert.Equal("REFUNDED", (await db.PremiumSubscriptionOrders.SingleAsync(row => row.OrderReference == "renewal-order")).State);
            }
            using (var scope = provider.CreateScope())
                Assert.IsType<NotFoundResult>(await Controller(scope, user).PublicCard(brokerId, default));

            store.Purchase = store.Purchase with { State = "Active", Order = new("PROCESSED", 49900, "INR") };
            Assert.Equal("Revoked", (await Verify(user))!.State);
            store.Purchase = store.Purchase with { State = "Active", OrderReference = "subsequent-order" };
            await Verify(user);
            clock.Now = store.Purchase.ExpiresAt!.Value;
            Assert.Equal(3, (await ReadUsage()).FreeRemaining);
        }
        finally
        {
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
            var settings = await db.ValuationUsageSettings.SingleAsync();
            settings.PremiumEnabled = false;
            settings.PremiumCheckoutEnabled = false;
            settings.BrokerCardsEnabled = false;
            await db.SaveChangesAsync();
        }

        PremiumController Controller(IServiceScope scope, Guid actor) => new(scope.ServiceProvider,
            scope.ServiceProvider.GetRequiredService<ValuationUsageService>(), clock, config)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext
                { User = new(new ClaimsIdentity([new(ClaimTypes.NameIdentifier, actor.ToString())], "fixture")) } }
        };
        async Task<SubscriptionView?> Verify(Guid actor)
        {
            using var scope = provider.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<PremiumSubscriptionService>().VerifyAsync(actor, Product, Token, default);
        }
        async Task<DailyValuationUsage> ReadUsage()
        {
            using var scope = provider.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ValuationUsageService>().GetUsageAsync(user, default);
        }
    }

    private static Guid AddUser(GreenartDbContext db)
    {
        var id = Guid.NewGuid();
        db.Users.Add(new() { Id = id, Email = $"{id}@example.invalid", GoogleSubjectId = id.ToString(), FullName = "Fixture" });
        return id;
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 10, 18, 29, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakePlay : IPlaySubscriptionVerifier, IStorePurchaseVerifier
    {
        public VerifiedSubscription? Purchase { get; set; }
        public bool IsConfigured => true;
        bool IStorePurchaseVerifier.IsConfigured(string provider) => false;
        public Task<VerifiedSubscription?> VerifyAsync(string product, string purchaseToken, CancellationToken ct) => Task.FromResult(Purchase);
        public Task AcknowledgeAsync(string product, string purchaseToken, CancellationToken ct) => Task.CompletedTask;
        public Task<VerifiedStorePurchase?> VerifyAsync(string provider, string product, string reference, CancellationToken ct) => Task.FromResult<VerifiedStorePurchase?>(null);
        public Task FinishAsync(string provider, string product, string reference, CancellationToken ct) => Task.CompletedTask;
    }
}
