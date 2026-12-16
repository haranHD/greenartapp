using System.Security.Cryptography;
using System.Text;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Valuation;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Services.Payments;

public sealed record SubscriptionView(string Product, string State, DateTimeOffset? StartsAt, DateTimeOffset? ExpiresAt,
    bool AutoRenews, DateTimeOffset UpdatedAt);

public sealed class PremiumSubscriptionService(GreenartDbContext db, ValuationUsageService usage, IPlaySubscriptionVerifier store,
    IDataProtectionProvider protection, IConfiguration config, TimeProvider clock)
{
    private IDataProtector Protector => protection.CreateProtector("premium-subscription-token-v1");
    public string Product => config["PLAY_PREMIUM_PRODUCT"]?.Trim() ?? string.Empty;
    public bool CheckoutApproved => Product.Length > 0 && config.GetValue<bool>("PREMIUM_CHECKOUT_APPROVED") && store.IsConfigured;
    public bool VerificationEnabled => CheckoutApproved ||
        (Product.Length > 0 && config.GetValue<bool>("PREMIUM_VERIFICATION_ENABLED") && store.IsConfigured);

    public static SubscriptionView View(PremiumSubscription row) =>
        new(row.Product, row.State, row.StartsAt, row.ExpiresAt, row.AutoRenews, row.UpdatedAt);

    private static string Reference(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public async Task<Guid?> StartCheckoutAsync(Guid user, CancellationToken ct)
    {
        if (!CheckoutApproved) return null;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await usage.LockUserAsync(user, ct);

        var settings = await usage.SettingsAsync(ct);
        var daily = await usage.GetUsageAsync(user, ct);
        var now = clock.GetUtcNow();
        if (!settings.PremiumEnabled || !settings.PremiumCheckoutEnabled || daily.PremiumExpiresAt.HasValue || daily.PaidAllowance > 0 ||
            await db.PremiumSubscriptions.AnyAsync(item => item.UserId == user && !item.Superseded &&
                (item.State == "Pending" || item.State == "Hold" || item.State == "Paused"), ct))
            return null;

        var hold = await db.ValuationCheckoutHolds.SingleOrDefaultAsync(row => row.UserId == user, ct);
        if (hold?.ExpiresAt > now) return null;
        if (hold is null)
        {
            hold = new() { UserId = user };
            db.ValuationCheckoutHolds.Add(hold);
        }
        hold.HoldId = Guid.NewGuid();
        hold.Provider = "android";
        hold.Product = Product;
        hold.ExpiresAt = now.AddMinutes(15);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return hold.HoldId;
    }

    public async Task<SubscriptionView?> VerifyAsync(Guid? expectedUser, string product, string token, CancellationToken ct)
    {
        if (!VerificationEnabled || product != Product || string.IsNullOrWhiteSpace(token) || token.Length > 2048)
            return null;

        var reference = Reference(token);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Serialize provider reads for a token so an older notification cannot overwrite a newer read.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"premium:" + reference}, 0))", ct);
        var row = await db.PremiumSubscriptions.SingleOrDefaultAsync(item => item.Reference == reference, ct);
        if (row is not null && expectedUser.HasValue && row.UserId != expectedUser) return null;

        var purchase = await store.VerifyAsync(product, token, ct);
        if (purchase is null || purchase.Product != product || (expectedUser.HasValue && purchase.UserId != expectedUser) ||
            (row is not null && purchase.UserId != row.UserId))
            return null;

        await usage.LockUserAsync(purchase.UserId, ct);
        if (!await db.Users.AnyAsync(user => user.Id == purchase.UserId && user.AccountStatus == AccountStatus.Active, ct))
            return null;
        // A later Play purchase may replace a previous token. Pending replacements must not remove existing benefits.
        string? replaces = null;
        if (purchase.LinkedToken is { Length: > 0 } linked && linked != token &&
            (purchase.State is "Active" or "Grace" or "Cancelled"))
        {
            replaces = Reference(linked);
            var old = await db.PremiumSubscriptions.SingleOrDefaultAsync(item => item.Reference == replaces, ct);
            if (old is not null)
            {
                if (old.UserId != purchase.UserId) return null;
                if (!old.Superseded)
                {
                    old.Superseded = true;
                    old.State = "Superseded";
                    old.AutoRenews = false;
                    old.UpdatedAt = clock.GetUtcNow();
                    Record(old);
                }
            }
        }

        // Refresh after acquiring the user lock because a linked token may have marked this one superseded.
        if (row is not null) await db.Entry(row).ReloadAsync(ct);
        if (row?.Superseded == true) return View(row);
        var superseded = await db.PremiumSubscriptions.AnyAsync(item => item.UserId == purchase.UserId &&
            item.ReplacesReference == reference, ct);
        if (superseded) purchase = purchase with { State = "Superseded", AutoRenews = false, NeedsAcknowledgement = false };
        var order = purchase.OrderReference is { Length: > 0 } orderId
            ? await db.PremiumSubscriptionOrders.SingleOrDefaultAsync(item => item.OrderReference == orderId, ct) : null;
        if (order is not null && order.Reference != reference) return null;
        // A final refund on one order cannot be undone by an older provider snapshot for that order.
        if (!superseded && (order?.State is "REFUNDED" or "CANCELED"))
            purchase = purchase with { State = "Revoked", NeedsAcknowledgement = false, AutoRenews = false, Order = null };

        var changed = row is null || row.State != purchase.State || row.ExpiresAt != purchase.ExpiresAt ||
            row.OrderReference != purchase.OrderReference || row.AutoRenews != purchase.AutoRenews;
        if (row is null)
        {
            row = new() { Reference = reference, UserId = purchase.UserId, Product = product, ProtectedToken = Protector.Protect(token) };
            db.PremiumSubscriptions.Add(row);
        }
        row.State = purchase.State;
        row.StartsAt = purchase.StartsAt;
        row.ExpiresAt = purchase.ExpiresAt;
        row.OrderReference = purchase.OrderReference;
        row.AutoRenews = purchase.AutoRenews;
        row.Superseded = superseded;
        row.ReplacesReference ??= replaces;
        row.UpdatedAt = clock.GetUtcNow();
        if (changed) Record(row);
        if (purchase.OrderReference is { Length: > 0 } verifiedOrderId && purchase.Order is { } verifiedOrder)
        {
            if (order is null)
            {
                order = new() { OrderReference = verifiedOrderId, Reference = reference };
                db.PremiumSubscriptionOrders.Add(order);
            }
            order.State = verifiedOrder.State;
            order.AmountMinor = verifiedOrder.AmountMinor ?? order.AmountMinor;
            order.Currency = verifiedOrder.Currency ?? order.Currency;
            order.UpdatedAt = row.UpdatedAt;
        }
        await db.ValuationCheckoutHolds.Where(hold => hold.UserId == purchase.UserId &&
            hold.Provider == "android" && hold.Product == product).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (purchase.NeedsAcknowledgement) await store.AcknowledgeAsync(product, token, ct);
        return View(row);
    }

    internal async Task ReconcileAsync(CancellationToken ct)
    {
        if (!VerificationEnabled) return;
        var cutoff = clock.GetUtcNow().AddDays(-60);
        var candidates = await db.PremiumSubscriptions.AsNoTracking()
            .Where(row => !row.Superseded && (row.ExpiresAt > cutoff || row.ExpiresAt == null))
            .OrderBy(row => row.UpdatedAt).Take(20).ToListAsync(ct);
        foreach (var item in candidates)
        {
            try
            {
                await VerifyAsync(item.UserId, item.Product, Protector.Unprotect(item.ProtectedToken), ct);
            }
            catch (Exception error) when (error is HttpRequestException or CryptographicException or System.Text.Json.JsonException ||
                error is OperationCanceledException && !ct.IsCancellationRequested)
            {
                // A rejected provider request cannot grant or extend access.
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    private void Record(PremiumSubscription row) => db.PremiumSubscriptionEvents.Add(new()
    {
        Id = Guid.NewGuid(), Reference = row.Reference, State = row.State, ExpiresAt = row.ExpiresAt,
        OrderReference = row.OrderReference, AutoRenews = row.AutoRenews, RecordedAt = clock.GetUtcNow()
    });
}
