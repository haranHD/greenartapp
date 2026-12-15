using Greenart.Api.Services.Memberships;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using Greenart.Api.Data;
using Greenart.Api.Models;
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
public sealed class PremiumController(IServiceProvider services, ValuationUsageService usage, TimeProvider clock,
    IConfiguration configuration) : ControllerBase
{
    private GreenartDbContext Db => services.GetRequiredService<GreenartDbContext>();
    private PremiumSubscriptionService Subscriptions => services.GetRequiredService<PremiumSubscriptionService>();
    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);

    [HttpGet("premium/membership")]
    [Authorize(Policy = "ValuationAccessPolicy")]
    public async Task<IActionResult> Membership(CancellationToken ct)
    {
        var settings = await usage.SettingsAsync(ct);
        var dailyUsage = await usage.GetUsageAsync(UserId, ct);
        var history = await Db.PremiumSubscriptions.AsNoTracking().Where(row => row.UserId == UserId)
            .OrderByDescending(row => row.UpdatedAt).Take(30).ToListAsync(ct);
        return Ok(new
        {
            usage = dailyUsage,
            settings.PremiumEnabled, settings.BrokerCardsEnabled, settings.PremiumAdditionalAllowance,
            storeProduct = Subscriptions.Product, canRestore = Subscriptions.VerificationEnabled,
            checkoutProduct = settings.PremiumEnabled && settings.PremiumCheckoutEnabled && Subscriptions.CheckoutApproved &&
                dailyUsage.PremiumExpiresAt is null && dailyUsage.PaidAllowance == 0 &&
                !history.Any(row => !row.Superseded && row.State is "Pending" or "Hold" or "Paused")
                ? Subscriptions.Product : null,
            history = history.Select(PremiumSubscriptionService.View)
        });
    }

    [HttpPost("premium/checkout")]
    [Authorize(Policy = "ValuationAccessPolicy")]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> StartPremiumCheckout(CancellationToken ct)
    {
        var hold = await Subscriptions.StartCheckoutAsync(UserId, ct);
        return hold.HasValue ? Ok(new { checkoutId = hold.Value }) : Conflict(new { code = "CheckoutUnavailable" });
    }

    [HttpPost("premium/verify")]
    [Authorize(Policy = "ValuationAccessPolicy")]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> Verify(SubscriptionProof proof, CancellationToken ct)
    {
        try
        {
            var subscription = await Subscriptions.VerifyAsync(UserId, proof.Product, proof.PurchaseToken, ct);
            return subscription is null ? BadRequest(new { code = "PurchaseUnverified" }) : Ok(subscription);
        }
        catch (Exception error) when (TemporaryFailure(error, ct))
        {
            return StatusCode(503, new { code = "PurchaseCheckUnavailable" });
        }
    }

    [HttpPost("payment-notifications/google-play")]
    [AllowAnonymous]
    [RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> PlayNotification(JsonElement envelope,
        [FromServices] PlayNotificationAuthentication authentication, CancellationToken ct)
    {
        try
        {
            if (!await authentication.IsAuthenticatedAsync(Request.Headers.Authorization.ToString(), ct))
                return Unauthorized();
            if (!Subscriptions.VerificationEnabled) return StatusCode(503);
            if (envelope.ValueKind != JsonValueKind.Object || !envelope.TryGetProperty("message", out var message) ||
                message.ValueKind != JsonValueKind.Object || !message.TryGetProperty("data", out var encoded) ||
                encoded.ValueKind != JsonValueKind.String) return BadRequest();
            using var document = JsonDocument.Parse(Convert.FromBase64String(encoded.GetString()!));
            var signal = document.RootElement;
            if (ReadString(signal, "packageName") != "group.greenart.mobile") return BadRequest();
            var property = signal.TryGetProperty("subscriptionNotification", out var subscription) ? subscription :
                signal.TryGetProperty("voidedPurchaseNotification", out var voided) ? voided : default;
            if (ReadString(property, "purchaseToken") is { Length: > 0 and <= 2048 } token)
                await Subscriptions.VerifyAsync(null, Subscriptions.Product, token, ct);
            return NoContent();
        }
        catch (Exception error) when (error is FormatException or JsonException)
        {
            return BadRequest();
        }
        catch (Exception error) when (TemporaryFailure(error, ct) ||
            error is Microsoft.IdentityModel.Tokens.SecurityTokenSignatureKeyNotFoundException)
        {
            return StatusCode(503);
        }
    }

    [HttpGet("premium/broker-card")]
    [Authorize(Policy = "ValuationAccessPolicy")]
    public async Task<IActionResult> MyCard(CancellationToken ct)
    {
        var card = await Db.PremiumBrokerProfiles.AsNoTracking().SingleOrDefaultAsync(row => row.UserId == UserId, ct);
        var expiry = await CardExpiry(UserId, ct);
        return Ok(new { card = card is null ? null : CardView(card, expiry), eligible = expiry.HasValue });
    }

    [HttpPut("premium/broker-card")]
    [Authorize(Policy = "ValuationAccessPolicy")]
    public async Task<IActionResult> SaveCard(BrokerCardInput request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.BrokerName) || string.IsNullOrWhiteSpace(request.BusinessName) ||
            string.IsNullOrWhiteSpace(request.OperatingLocation) ||
            (!string.IsNullOrWhiteSpace(request.PhotoUrl) &&
             (!Uri.TryCreate(request.PhotoUrl, UriKind.Absolute, out var photo) || photo.Scheme != Uri.UriSchemeHttps ||
              !string.IsNullOrEmpty(photo.UserInfo) || !string.IsNullOrEmpty(photo.Query) || !string.IsNullOrEmpty(photo.Fragment))))
            return BadRequest();

        await using var transaction = await Db.Database.BeginTransactionAsync(ct);
        await usage.LockUserAsync(UserId, ct);
        var expiry = await CardExpiry(UserId, ct);
        if (!expiry.HasValue) return Forbid();
        var card = await Db.PremiumBrokerProfiles.SingleOrDefaultAsync(row => row.UserId == UserId, ct);
        if (card?.Suspended == true) return Forbid();
        if (card is null)
        {
            card = new() { UserId = UserId, BrokerId = Guid.NewGuid() };
            Db.PremiumBrokerProfiles.Add(card);
        }
        card.BrokerName = request.BrokerName.Trim();
        card.BusinessName = request.BusinessName.Trim();
        card.OperatingLocation = request.OperatingLocation.Trim();
        card.BusinessDescription = request.BusinessDescription?.Trim();
        card.PhotoUrl = string.IsNullOrWhiteSpace(request.PhotoUrl) ? null : request.PhotoUrl.Trim();
        card.PublicPhone = request.SharePhone ? request.Phone?.Trim() : null;
        card.UpdatedAt = clock.GetUtcNow();
        await Db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Ok(CardView(card, expiry));
    }

    [HttpGet("broker-cards/{brokerId:guid}")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> PublicCard(Guid brokerId, CancellationToken ct)
    {
        var card = await Db.PremiumBrokerProfiles.AsNoTracking().SingleOrDefaultAsync(row => row.BrokerId == brokerId, ct);
        if (card is null || card.Suspended || await CardExpiry(card.UserId, ct) is not { } expiry) return NotFound();
        return Ok(CardView(card, expiry));
    }

    [HttpGet("admin/premium")]
    [Authorize(Policy = "AdministratorPolicy")]
    public async Task<IActionResult> Admin([FromQuery, MaxLength(120)] string? q, [FromQuery, MaxLength(20)] string? state,
        int page = 1, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var active = PremiumEntitlements.Active(Db, now);
        var customers = Db.Users.AsNoTracking().Where(user => user.AccountStatus == AccountStatus.Active);
        var search = q?.Trim().ToLowerInvariant();
        Guid.TryParse(search, out var identifier);
        var filter = from row in Db.PremiumSubscriptions.AsNoTracking()
                     join user in Db.Users.AsNoTracking() on row.UserId equals user.Id
                     where (state == null || state == row.State) &&
                         (string.IsNullOrEmpty(search) || user.Id == identifier || user.FullName.ToLower().Contains(search) ||
                          user.Email.ToLower().Contains(search) || row.OrderReference != null && row.OrderReference.ToLower().Contains(search))
                     orderby row.UpdatedAt descending, row.Reference
                     select new { row.UserId, user.FullName, row.Product, row.State, row.StartsAt, row.ExpiresAt,
                         row.AutoRenews, row.OrderReference, provider = "android" };
        var offset = (Math.Clamp(page, 1, 10000) - 1) * 20;
        var subscriptions = await filter.Skip(offset).Take(21).ToListAsync(ct);
        var cards = await Db.PremiumBrokerProfiles.AsNoTracking()
            .Where(row => string.IsNullOrEmpty(search) || row.BrokerId == identifier || row.BrokerName.ToLower().Contains(search))
            .OrderByDescending(row => row.UpdatedAt).ThenBy(row => row.BrokerId).Skip(offset).Take(21).ToListAsync(ct);
        var ownerIds = cards.Select(row => row.UserId).ToArray();
        var activeCards = await active.Where(row => ownerIds.Contains(row.UserId)).GroupBy(row => row.UserId)
            .ToDictionaryAsync(group => group.Key, group => group.Max(row => row.ExpiresAt), ct);
        var settings = await usage.SettingsAsync(ct);
        var subscriberIds = subscriptions.Select(item => item.UserId).Distinct().ToArray();
        var refs = Db.PremiumSubscriptions.Where(row => subscriberIds.Contains(row.UserId))
            .Select(row => row.Reference);
        var events = await Db.PremiumSubscriptionEvents.AsNoTracking().Where(row => refs.Contains(row.Reference))
            .OrderByDescending(row => row.RecordedAt).Take(40)
            .Select(row => new { row.State, row.ExpiresAt, row.OrderReference, row.AutoRenews, row.RecordedAt }).ToListAsync(ct);
        var revenue = await Db.PremiumSubscriptionOrders.AsNoTracking()
            .Where(order => order.State == "PROCESSED" && order.Currency != null && order.AmountMinor != null)
            .GroupBy(order => order.Currency).Select(group => new { currency = group.Key, amountMinor = group.Sum(order => order.AmountMinor) })
            .ToListAsync(ct);
        return Ok(new
        {
            settings.PremiumEnabled, settings.BrokerCardsEnabled, settings.PremiumAdditionalAllowance, settings.PremiumCheckoutEnabled, settings.Revision,
            metrics = new
            {
                freeUsers = await customers.CountAsync(user => !settings.PremiumEnabled || !active.Any(row => row.UserId == user.Id), ct),
                activeSubscribers = settings.PremiumEnabled ? await active.Select(row => row.UserId).Distinct().CountAsync(ct) : 0,
                expired = await Db.PremiumSubscriptions.CountAsync(row => row.State == "Expired" ||
                    ((row.State == "Active" || row.State == "Grace" || row.State == "Cancelled") && row.ExpiresAt <= now), ct),
                cancelled = await Db.PremiumSubscriptions.CountAsync(row => row.State == "Cancelled", ct),
                pending = await Db.PremiumSubscriptions.CountAsync(row => row.State == "Pending", ct),
                revoked = await Db.PremiumSubscriptions.CountAsync(row => row.State == "Revoked", ct),
                dayPassPurchases = await Db.ValuationDayPasses.CountAsync(ct),
                premiumRefunds = await Db.PremiumSubscriptionOrders.CountAsync(row => row.State == "REFUNDED" || row.State == "PARTIALLY_REFUNDED", ct)
            },
            subscriptions = subscriptions.Take(20), events, revenue,
            brokers = cards.Take(20).Select(row => CardView(row, settings.PremiumEnabled && settings.BrokerCardsEnabled
                ? activeCards.GetValueOrDefault(row.UserId) : null)),
            hasMore = subscriptions.Count > 20 || cards.Count > 20
        });
    }

    [HttpPut("admin/premium/settings")]
    [Authorize(Policy = "AdministratorPolicy")]
    public async Task<IActionResult> UpdateSettings(PremiumSettingsInput request, CancellationToken ct)
    {
        var row = await Db.ValuationUsageSettings.SingleAsync(item => item.Id == 1, ct);
        if (row.Revision != request.Revision) return Conflict();
        row.PremiumEnabled = request.PremiumEnabled;
        row.PremiumCheckoutEnabled = request.PremiumCheckoutEnabled;
        row.BrokerCardsEnabled = request.BrokerCardsEnabled;
        row.PremiumAdditionalAllowance = request.PremiumAdditionalAllowance;
        row.Revision++;
        Audit("PremiumSettingsUpdated", $"Revision {row.Revision}: premium {row.PremiumEnabled}, checkout {row.PremiumCheckoutEnabled}, cards {row.BrokerCardsEnabled}, additional searches {row.PremiumAdditionalAllowance}.");
        try { await Db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        return Ok(new { row.Revision });
    }

    [HttpPut("admin/premium/broker-cards/{brokerId:guid}")]
    [Authorize(Policy = "AdministratorPolicy")]
    public async Task<IActionResult> ModerateCard(Guid brokerId, BrokerModerationInput request, CancellationToken ct)
    {
        var owner = await Db.PremiumBrokerProfiles.Where(row => row.BrokerId == brokerId).Select(row => (Guid?)row.UserId).SingleOrDefaultAsync(ct);
        if (!owner.HasValue) return NotFound();
        await using var transaction = await Db.Database.BeginTransactionAsync(ct);
        await usage.LockUserAsync(owner.Value, ct);
        var card = await Db.PremiumBrokerProfiles.SingleAsync(row => row.BrokerId == brokerId, ct);
        if (card.Suspended != request.Suspended)
        {
            card.Suspended = request.Suspended;
            card.UpdatedAt = clock.GetUtcNow();
            Audit("BrokerCardModerated", $"Broker {brokerId}: suspended {request.Suspended}.");
            await Db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return Ok(new { card.Suspended });
    }

    private void Audit(string action, string detail) => Db.ValuationUsageAudit.Add(new()
        { Id = Guid.NewGuid(), ActorId = UserId, Action = action, Detail = detail, CreatedAt = clock.GetUtcNow() });

    private async Task<DateTimeOffset?> CardExpiry(Guid user, CancellationToken ct)
    {
        var settings = await usage.SettingsAsync(ct);
        if (!settings.BrokerCardsEnabled ||
            !await Db.Users.AnyAsync(row => row.Id == user && row.AccountStatus == AccountStatus.Active, ct)) return null;
        if (services.GetService<MembershipAccessService>() is { } access) return await access.EffectiveExpiry(user, clock.GetUtcNow(), ct);
        return settings.PremiumEnabled ? await PremiumEntitlements.ExpiryAsync(Db, user, clock.GetUtcNow(), ct) : null;
    }

    private object CardView(PremiumBrokerProfile card, DateTimeOffset? expiry)
    {
        var active = expiry.HasValue && !card.Suspended;
        var origin = configuration["BROKER_CARD_PUBLIC_ORIGIN"];
        var publicUrl = active && Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps && uri.AbsolutePath == "/" &&
            string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment)
            ? new Uri(uri, $"?broker={card.BrokerId:D}").AbsoluteUri : null;
        return new { card.BrokerId, card.BrokerName, card.BusinessName, card.OperatingLocation, card.BusinessDescription,
            card.PublicPhone, card.PhotoUrl, card.Suspended, active, expiresAt = expiry, publicUrl };
    }

    private static bool TemporaryFailure(Exception error, CancellationToken ct) =>
        error is HttpRequestException or System.Security.Cryptography.CryptographicException or InvalidOperationException or JsonException ||
        error is OperationCanceledException && !ct.IsCancellationRequested;

    private static string? ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

public sealed record SubscriptionProof([Required, StringLength(120)] string Product, [Required, StringLength(2048)] string PurchaseToken);
public sealed record PremiumSettingsInput(bool PremiumEnabled, bool PremiumCheckoutEnabled, bool BrokerCardsEnabled,
    [Range(0, 30)] int PremiumAdditionalAllowance, [Range(1, int.MaxValue - 1)] int Revision);
public sealed record BrokerModerationInput(bool Suspended);
public sealed record BrokerCardInput([Required, StringLength(120)] string BrokerName,
    [Required, StringLength(150)] string BusinessName, [Required, StringLength(150)] string OperatingLocation,
    [StringLength(500)] string? BusinessDescription, [StringLength(500)] string? PhotoUrl,
    [RegularExpression(@"^[+0-9 ()-]{5,25}$")] string? Phone, bool SharePhone);
