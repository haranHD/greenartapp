using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Greenart.Api.Data;
using Greenart.Api.Services.Payments;
using Greenart.Api.Services.Valuation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ValuationMonetizationController(IServiceProvider services, ValuationUsageService usage,
    TimeProvider clock) : ControllerBase
{
    private GreenartDbContext Db => services.GetRequiredService<GreenartDbContext>();

    [HttpGet("valuation-payments")]
    [Authorize(Policy = "CustomerPolicy")]
    public async Task<IActionResult> History(CancellationToken ct)
    {
        if (!UserId(out var user)) return Unauthorized();
        var rows = await Db.ValuationDayPasses.AsNoTracking().Where(row => row.UserId == user)
            .OrderByDescending(row => row.PurchasedAt).Take(30).ToListAsync(ct);
        var subscriptionItems = await (from order in Db.PremiumSubscriptionOrders.AsNoTracking()
                                     join subscription in Db.PremiumSubscriptions.AsNoTracking()
                                         on order.Reference equals subscription.Reference
                                     where subscription.UserId == user
                                     orderby order.UpdatedAt descending, order.OrderReference
                                     select new { order.OrderReference, order.State, order.AmountMinor, order.Currency,
                                         order.UpdatedAt, subscription.Product }).Take(30).ToListAsync(ct);
        return Ok(new { items = rows.Select(ValuationPaymentService.View), subscriptionItems });
    }

    [HttpPost("valuation-payments/checkout")]
    [Authorize(Policy = "CustomerPolicy")]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> StartCheckout(CheckoutRequest request, CancellationToken ct)
    {
        if (!UserId(out var user)) return Unauthorized();
        var hold = await services.GetRequiredService<ValuationPaymentService>()
            .StartCheckoutAsync(user, request.Provider, request.Product, ct);
        return hold is null ? Conflict(new { code = "CheckoutUnavailable" }) : Ok(new { checkoutId = hold.Value });
    }

    [HttpPost("valuation-payments/checkout/{checkoutId:guid}/cancel")]
    [Authorize(Policy = "CustomerPolicy")]
    public async Task<IActionResult> CancelCheckout(Guid checkoutId, CancellationToken ct)
    {
        if (!UserId(out var user)) return Unauthorized();
        await services.GetRequiredService<ValuationPaymentService>().CancelCheckoutAsync(user, checkoutId, ct);
        return Ok(new { cancelled = true });
    }

    [HttpPost("valuation-payments/verify")]
    [Authorize(Policy = "CustomerPolicy")]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> Verify(PurchaseVerificationRequest request, CancellationToken ct)
    {
        if (!UserId(out var user)) return Unauthorized();
        try
        {
            var payment = await services.GetRequiredService<ValuationPaymentService>()
                .VerifyAsync(user, request.Provider, request.Product, request.PurchaseReference, ct);
            return payment is null ? BadRequest(new { code = "PurchaseUnverified" }) : Ok(payment);
        }
        catch (Exception error) when (error is HttpRequestException or CryptographicException or InvalidOperationException or
            JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return StatusCode(503, new { code = "PurchaseCheckUnavailable" });
        }
    }

    [HttpGet("admin/valuation-monetization")]
    [Authorize(Policy = "AdministratorPolicy")]
    public async Task<IActionResult> AdminDashboard([FromQuery, MaxLength(120)] string? q,
        [FromQuery, MaxLength(12)] string? state, int page = 1, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var date = ValuationUsageService.UsageDate(now);
        var start = ValuationUsageService.ResetAt(date.AddDays(-1));
        var end = ValuationUsageService.ResetAt(date);
        var settings = await usage.SettingsAsync(ct);
        var today = Db.ValuationUsageRequests.AsNoTracking().Where(row => row.UsageDate == date);
        var todaysPayments = Db.ValuationDayPasses.AsNoTracking().Where(row => row.PurchasedAt >= start && row.PurchasedAt < end);
        var active = Db.ValuationDayPasses.AsNoTracking().Where(row => row.State == "Verified" && row.ExpiresAt > now);
        var paidRevenue = await todaysPayments.Where(row => row.State == "Verified" && row.AmountMinor != null && row.Currency != null)
            .GroupBy(row => row.Currency).Select(group => new { currency = group.Key, amountMinor = group.Sum(row => row.AmountMinor) })
            .ToListAsync(ct);
        var metrics = new
        {
            requests = await today.CountAsync(ct),
            freeConsumed = await today.CountAsync(row => row.State == "Consumed" && !row.Paid, ct),
            paidConsumed = await today.CountAsync(row => row.State == "Consumed" && row.Paid, ct),
            usersAtLimit = await today.Where(row => row.State == "Consumed" && !row.Paid)
                .GroupBy(row => row.UserId).Where(group => group.Count() >= settings.FreeAllowance)
                .Select(group => group.Key).Union(today.Where(row => row.State == "Denied").Select(row => row.UserId)).CountAsync(ct),
            purchases = await todaysPayments.CountAsync(ct),
            activePremiumUsers = await active.Select(row => row.UserId).Distinct().CountAsync(ct),
            expiredPasses = await Db.ValuationDayPasses.CountAsync(row => row.State == "Verified" && row.ExpiresAt <= now, ct),
            successfulPayments = await todaysPayments.CountAsync(row => row.State == "Verified", ct),
            failedPayments = await todaysPayments.CountAsync(row => row.State == "Failed" || row.State == "Revoked", ct),
            refunds = await todaysPayments.CountAsync(row => row.State == "Refunded", ct),
            grossVerified = paidRevenue
        };
        var search = q?.Trim().ToLowerInvariant();
        var matches = from payment in Db.ValuationDayPasses.AsNoTracking()
                      join user in Db.Users.AsNoTracking() on payment.UserId equals user.Id
                      where (string.IsNullOrEmpty(state) || state == payment.State)
                          && (string.IsNullOrEmpty(search) || user.Email.ToLower().Contains(search) ||
                            user.FullName.ToLower().Contains(search) || payment.Reference.ToLower().StartsWith(search))
                      orderby payment.PurchasedAt descending, payment.Id
                      select new { payment, user.FullName, user.Email };
        var rows = await matches.Skip((Math.Clamp(page, 1, 10000) - 1) * 20).Take(21).ToListAsync(ct);
        var audit = await Db.ValuationUsageAudit.AsNoTracking().OrderByDescending(row => row.CreatedAt).Take(10)
            .Select(row => new { row.Id, row.ActorId, row.Action, row.Detail, row.CreatedAt }).ToListAsync(ct);
        return Ok(new
        {
            settings, metrics, audit, resetAt = end, checkoutApproved = usage.CheckoutAllowed(settings),
            items = rows.Take(20).Select(row => new { payment = ValuationPaymentService.View(row.payment), row.FullName, row.Email }),
            hasMore = rows.Count > 20
        });
    }

    [HttpPut("admin/valuation-monetization/settings")]
    [Authorize(Policy = "AdministratorPolicy")]
    public async Task<IActionResult> SaveSettings(ValuationUsageSettingsRequest request,
        [FromServices] IConfiguration configuration, CancellationToken ct)
    {
        if (!UserId(out var user)) return Unauthorized();
        if (request.PaidAllowance > request.DailyPaidCap ||
            request.Enabled && (!configuration.GetValue<bool>("VALUATION_CHECKOUT_APPROVED") ||
                request.PaidAllowance < 1 || request.AndroidProduct is null && request.IosProduct is null))
            return BadRequest(new { error = "Enabling checkout requires approved provider configuration, a product, and a bounded paid allowance." });

        var row = await Db.ValuationUsageSettings.SingleAsync(entry => entry.Id == 1, ct);
        if (row.Revision != request.Revision) return Conflict(new { error = "Settings changed. Reload before saving." });
        row.FreeAllowance = request.FreeAllowance;
        row.PaidAllowance = request.PaidAllowance;
        row.DailyPaidCap = request.DailyPaidCap;
        row.Enabled = request.Enabled;
        row.AndroidProduct = request.AndroidProduct;
        row.IosProduct = request.IosProduct;
        row.Revision++;
        Db.ValuationUsageAudit.Add(new()
        {
            Id = Guid.NewGuid(), ActorId = user, Action = "UsageSettingsUpdated", CreatedAt = clock.GetUtcNow(),
            Detail = $"Revision {row.Revision}. Free {row.FreeAllowance}. Paid {row.PaidAllowance}. Cap {row.DailyPaidCap}. Checkout enabled {row.Enabled}."
        });
        try
        {
            await Db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { error = "Settings changed. Reload before saving." });
        }
        return Ok(row);
    }

    private bool UserId(out Guid user) => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ??
        User.FindFirstValue("sub"), out user);
}

public sealed record PurchaseVerificationRequest(
    [Required, RegularExpression("^(android|ios)$")] string Provider,
    [Required, RegularExpression("^[a-zA-Z0-9._-]{1,120}$")] string Product,
    [Required, StringLength(2048)] string PurchaseReference);

public sealed record ValuationUsageSettingsRequest(
    [Range(0, 30)] int FreeAllowance,
    [Range(0, 100)] int PaidAllowance,
    [Range(0, 100)] int DailyPaidCap,
    bool Enabled,
    [RegularExpression("^[a-zA-Z0-9._-]{1,120}$")] string? AndroidProduct,
    [RegularExpression("^[a-zA-Z0-9._-]{1,120}$")] string? IosProduct,
    [Range(1, int.MaxValue - 1)] int Revision);

public sealed record CheckoutRequest(
    [Required, RegularExpression("^(android|ios)$")] string Provider,
    [Required, RegularExpression("^[a-zA-Z0-9._-]{1,120}$")] string Product);
