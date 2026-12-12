using System.Security.Cryptography;
using System.Text;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Valuation;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Services.Payments;

public sealed record DayPassView(Guid Id, string Provider, string Product, string Reference, string State,
    int Allowance, long? AmountMinor, string? Currency, DateTimeOffset PurchasedAt, DateTimeOffset ExpiresAt);

public sealed class ValuationPaymentService(GreenartDbContext db, ValuationUsageService usage,
    IStorePurchaseVerifier store, IDataProtectionProvider protector, TimeProvider clock, IConfiguration config)
{
    private readonly IDataProtector referenceProtector = protector.CreateProtector("Greenart.ValuationBilling.Reference.v1");

    public static DayPassView View(ValuationDayPass row) =>
        new(row.Id, row.Provider, row.Product, row.Reference[..12], row.State,
            row.Allowance, row.AmountMinor, row.Currency, row.PurchasedAt, row.ExpiresAt);

    public async Task<Guid?> StartCheckoutAsync(Guid user, string provider, string product, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await usage.LockUserAsync(user, ct);
        var availability = await usage.GetUsageAsync(user, ct);
        var approvedProduct = provider == "android" ? availability.AndroidProduct : availability.IosProduct;
        if (!availability.CheckoutAvailable || approvedProduct != product) return null;
        var now = clock.GetUtcNow();
        var hold = await db.ValuationCheckoutHolds.SingleOrDefaultAsync(item => item.UserId == user, ct);
        if (hold?.ExpiresAt > now) return null;
        if (hold is null)
        {
            hold = new() { UserId = user };
            db.ValuationCheckoutHolds.Add(hold);
        }

        hold.HoldId = Guid.NewGuid();
        hold.Provider = provider;
        hold.Product = product;
        hold.ExpiresAt = now.AddMinutes(15);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return hold.HoldId;
    }

    public async Task CancelCheckoutAsync(Guid user, Guid hold, CancellationToken ct)
    {
        await db.ValuationCheckoutHolds.Where(row => row.UserId == user && row.HoldId == hold).ExecuteDeleteAsync(ct);
    }

    public async Task<DayPassView?> VerifyAsync(Guid user, string provider, string product, string reference, CancellationToken ct)
    {
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(reference)));
        var existing = await db.ValuationDayPasses.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Provider == provider && row.Reference == fingerprint, ct);
        var settings = await usage.SettingsAsync(ct);
        var productId = provider == "android" ? settings.AndroidProduct : settings.IosProduct;
        if (!config.GetValue<bool>("VALUATION_CHECKOUT_APPROVED") || !store.IsConfigured(provider)) return null;
        if (existing is not null)
        {
            if (existing.UserId != user || existing.Product != product) return null;
        }
        else if (!usage.CheckoutAllowed(settings) || product != productId)
        {
            if (!await db.ValuationCheckoutHolds.AnyAsync(row => row.UserId == user && row.Provider == provider &&
                row.Product == product && row.ExpiresAt > clock.GetUtcNow(), ct)) return null;
        }

        var proof = await store.VerifyAsync(provider, product, reference, ct);
        if (proof is null || proof.UserId != user || proof.PurchasedAt > clock.GetUtcNow().AddMinutes(5)) return null;

        ValuationDayPass payment;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await usage.LockUserAsync(user, ct);
            var row = await db.ValuationDayPasses.SingleOrDefaultAsync(item => item.Provider == provider && item.Reference == fingerprint, ct);
            if (row?.UserId is { } paymentOwner && paymentOwner != user) return null;
            payment = row ?? new() {
                Id = Guid.NewGuid(), UserId = user, Provider = provider, Product = product, Reference = fingerprint,
                ProtectedReference = referenceProtector.Protect(reference)
            };

            var prior = payment.State;
            if (prior is "Refunded" or "Revoked") return View(payment);
            var next = prior == "Verified" && proof.State == "Pending" ? prior : proof.State;
            if (row is null || prior == "Pending")
            {
                payment.PurchasedAt = proof.PurchasedAt;
                payment.ExpiresAt = ValuationUsageService.ResetAt(ValuationUsageService.UsageDate(proof.PurchasedAt));
            }
            if (next == "Verified" && prior != "Verified")
            {
                var alreadyGranted = await db.ValuationDayPasses.Where(item => item.UserId == user && item.State == "Verified" &&
                    item.ExpiresAt == payment.ExpiresAt).SumAsync(item => (int?)item.Allowance, ct) ?? 0;
                payment.Allowance = Math.Min(settings.PaidAllowance, Math.Max(0, settings.DailyPaidCap - alreadyGranted));
            }
            payment.AmountMinor = proof.AmountMinor ?? payment.AmountMinor;
            payment.Currency = proof.Currency ?? payment.Currency;
            payment.State = next;
            payment.NeedsFinish = next == "Verified" && proof.NeedsFinish;
            payment.UpdatedAt = clock.GetUtcNow();
            if (row is null) db.ValuationDayPasses.Add(payment);
            if (prior != next)
                db.ValuationUsageAudit.Add(new()
                {
                    Id = Guid.NewGuid(), ActorId = user, Action = "StorePaymentStateChanged",
                    Detail = $"{payment.Id:N} {prior} {next}", CreatedAt = payment.UpdatedAt
                });
            await db.SaveChangesAsync(ct);
            if (next is "Verified" or "Failed" or "Refunded" or "Revoked")
                await db.ValuationCheckoutHolds.Where(hold => hold.UserId == user && hold.Provider == provider &&
                    hold.Product == product).ExecuteDeleteAsync(ct);
            await transaction.CommitAsync(ct);
        }

        if (payment.NeedsFinish)
        {
            await store.FinishAsync(provider, product, reference, ct);
            payment.NeedsFinish = false;
            await db.SaveChangesAsync(ct);
        }
        return View(payment);
    }

    public async Task ReconcileAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var pending = await db.ValuationDayPasses.AsNoTracking().Where(row =>
                ((row.ExpiresAt >= now.AddDays(-30) && (row.State == "Verified" || row.State == "Pending")) || row.NeedsFinish) &&
                row.UpdatedAt < now.AddMinutes(-5))
            .OrderBy(row => row.UpdatedAt).Take(40).ToListAsync(ct);
        foreach (var row in pending)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await VerifyAsync(row.UserId, row.Provider, row.Product, referenceProtector.Unprotect(row.ProtectedReference), ct);
            }
            catch (Exception error) when (error is HttpRequestException or CryptographicException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                // Keep the last verified state on provider or key-ring interruptions.
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }
    }
}

public sealed class ValuationPaymentReconciler(IServiceScopeFactory scopes, IConfiguration config,
    ILogger<ValuationPaymentReconciler> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var dayPassApproved = config.GetValue<bool>("VALUATION_CHECKOUT_APPROVED");
        var premiumApproved = config.GetValue<bool>("PREMIUM_CHECKOUT_APPROVED") || config.GetValue<bool>("PREMIUM_VERIFICATION_ENABLED");
        if (!dayPassApproved && !premiumApproved) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                if (premiumApproved)
                    await scope.ServiceProvider.GetRequiredService<PremiumSubscriptionService>().ReconcileAsync(stoppingToken);
                if (dayPassApproved)
                    await scope.ServiceProvider.GetRequiredService<ValuationPaymentService>().ReconcileAsync(stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Valuation payment reconciliation deferred ({ErrorType}).", error.GetType().Name);
            }
        }
    }
}
