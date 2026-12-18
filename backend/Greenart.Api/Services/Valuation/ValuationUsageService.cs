using Greenart.Api.Services.Memberships;
using System.Security.Cryptography;
using System.Text.Json;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Greenart.Api.Services.Valuation;

public sealed record DailyValuationUsage(int FreeAllowance, int FreeUsed, int FreeRemaining,
    int PaidAllowance, int PaidUsed, int PaidRemaining, DateTimeOffset ResetAt,
    bool CheckoutAvailable, int PremiumAllowance, string? AndroidProduct, string? IosProduct,
    int PremiumAdditionalAllowance, DateTimeOffset? PremiumExpiresAt);

internal sealed record ValuationReservation(string? Error, Guid RequestId, Guid? LeaseId, Guid? SnapshotId, bool Replay);

public sealed class ValuationUsageService(IServiceProvider services, TimeProvider clock,
    IMemoryCache memory, IConfiguration configuration)
{
    private static readonly TimeZoneInfo Ist = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private GreenartDbContext Db => services.GetRequiredService<GreenartDbContext>();

    public static DateOnly UsageDate(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Ist).DateTime);
    public static DateTimeOffset ResetAt(DateOnly date) =>
        new DateTimeOffset(date.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(5.5)).ToUniversalTime();

    internal async Task LockUserAsync(Guid user, CancellationToken ct) =>
        await Db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"usage:" + user.ToString()}, 0))", ct);

    internal Task<ValuationUsageSettings> SettingsAsync(CancellationToken ct) =>
        Db.ValuationUsageSettings.AsNoTracking().SingleAsync(setting => setting.Id == 1, ct);

    // Migration 010 adds the membership tables and extra-search switch atomically.
    // During rollout keep using the existing subscription ledger on older databases.
    internal async Task<(ValuationUsageSettings Settings, bool Legacy)> UsageSettingsAsync(CancellationToken ct)
    {
        var legacy = await Db.Database.SqlQuery<bool>(
            $"""SELECT to_regclass('public.user_memberships') IS NULL AS "Value" """).SingleAsync(ct);
        if (!legacy) return (await SettingsAsync(ct), false);

        var settings = await Db.ValuationUsageSettings
            // Before migration 007 only the base allowance fields exist.
            .FromSqlRaw("""
                SELECT id, free_allowance, paid_allowance, daily_paid_cap, enabled,
                       android_product, ios_product, revision,
                       COALESCE((to_jsonb(s)->>'premium_enabled')::boolean, false) AS premium_enabled,
                       COALESCE((to_jsonb(s)->>'premium_additional_allowance')::integer, 0) AS premium_additional_allowance,
                       COALESCE((to_jsonb(s)->>'broker_cards_enabled')::boolean, false) AS broker_cards_enabled,
                       false AS premium_checkout_enabled, true AS extra_searches_enabled
                FROM public.valuation_usage_settings s
                """)
            .AsNoTracking().SingleAsync(s => s.Id == 1, ct);
        return (settings, true);
    }

    internal bool CheckoutAllowed(ValuationUsageSettings settings) =>
        settings.Enabled && settings.PaidAllowance > 0 && settings.DailyPaidCap >= settings.PaidAllowance &&
        configuration.GetValue<bool>("VALUATION_CHECKOUT_APPROVED");

    public async Task<DailyValuationUsage> GetUsageAsync(Guid user, CancellationToken ct) =>
        await ReadUsageAsync(user, clock.GetUtcNow(), false, ct);

    private async Task<DailyValuationUsage> ReadUsageAsync(Guid user,
        DateTimeOffset now, bool includeHeld, CancellationToken ct)
    {
        var (settings, legacy) = await UsageSettingsAsync(ct);
        var date = UsageDate(now);
        var heldOrUsed = await Db.ValuationUsageRequests.AsNoTracking()
            .Where(row => row.UserId == user && row.UsageDate == date &&
                (row.State == "Consumed" || (includeHeld && row.State == "Reserved" && row.LeaseUntil > now)))
            .GroupBy(row => row.Paid)
            .Select(group => new { Paid = group.Key, Count = group.Count() }).ToListAsync(ct);
        var freeUsed = heldOrUsed.FirstOrDefault(row => !row.Paid)?.Count ?? 0;
        var paidUsed = heldOrUsed.FirstOrDefault(row => row.Paid)?.Count ?? 0;
        var paidAllowance = await Db.ValuationDayPasses.AsNoTracking().Where(row =>
            row.UserId == user && row.State == "Verified" && row.ExpiresAt > now)
            .SumAsync(row => (int?)row.Allowance, ct) ?? 0;
        var premiumExpiry = !legacy && services.GetService<MembershipAccessService>() is { } membership
            ? await membership.EffectiveExpiry(user, now, ct) : settings.PremiumEnabled ? await PremiumEntitlements.ExpiryAsync(Db, user, now, ct) : null;
        var premiumExtra = FeaturePermissionService.Extra(settings, premiumExpiry.HasValue);
        var standardAllowance = settings.FreeAllowance + premiumExtra;
        // Existing Day Passes remain usable. Premium members cannot start another Day Pass checkout.
        var store = services.GetRequiredService<IStorePurchaseVerifier>();
        var canBuy = !premiumExpiry.HasValue && CheckoutAllowed(settings) && settings.DailyPaidCap - paidAllowance >= settings.PaidAllowance;
        var android = canBuy && store.IsConfigured("android") ? settings.AndroidProduct : null;
        var ios = canBuy && store.IsConfigured("ios") ? settings.IosProduct : null;
        return new(settings.FreeAllowance, freeUsed, Math.Max(0, standardAllowance - freeUsed),
            paidAllowance, paidUsed, Math.Max(0, paidAllowance - paidUsed), ResetAt(date),
            android is not null || ios is not null, settings.PaidAllowance, android, ios, premiumExtra, premiumExpiry);
    }

    internal async Task<ValuationReservation> ReserveAsync(Guid user, AreaMarketEstimateRequest request, CancellationToken ct)
    {
        var id = request.IdempotencyKey is { } key && key != Guid.Empty ? key : Guid.NewGuid();
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { request.Latitude, request.Longitude, request.IncludeIndustrial, request.AcceptOlderResearch })));
        await using var transaction = await Db.Database.BeginTransactionAsync(ct);
        await LockUserAsync(user, ct);
        var now = clock.GetUtcNow();
        var row = await Db.ValuationUsageRequests.SingleOrDefaultAsync(item => item.UserId == user && item.RequestId == id, ct);
        if (row is not null)
        {
            if (row.Fingerprint != fingerprint) return new("ValuationRequestConflict", id, null, null, false);
            if (row.State == "Consumed") return new(null, id, null, row.SnapshotId, true);
            if (row.State == "Reserved" && row.LeaseUntil > now) return new("ValuationRequestPending", id, null, null, false);
        }
        else
        {
            row = new() { UserId = user, RequestId = id, Fingerprint = fingerprint, CreatedAt = now };
            Db.ValuationUsageRequests.Add(row);
        }

        var usage = await ReadUsageAsync(user, now, true, ct);
        var paid = usage.FreeRemaining == 0 && usage.PaidRemaining > 0;
        var denied = usage.FreeRemaining == 0 && !paid;
        row.Paid = paid;
        row.State = denied ? "Denied" : "Reserved";
        row.UsageDate = UsageDate(now);
        row.UpdatedAt = now;
        row.LeaseId = Guid.NewGuid();
        row.LeaseUntil = now.AddMinutes(8);
        await Db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(denied ? "DailyValuationLimit" : null, id, denied ? null : row.LeaseId, null, false);
    }

    internal async Task<bool> FinishAsync(Guid user, ValuationReservation reservation,
        ValuationExecutionOutcome? outcome, CancellationToken ct)
    {
        var supported = outcome is { IsSuccess: true, Response.IsSynthetic: false } &&
            outcome.Response.Categories.Any(category => category is { Status: "Available", Central.PerCent: > 0 });
        var now = clock.GetUtcNow();
        var affected = await Db.ValuationUsageRequests.Where(row => row.UserId == user &&
                row.RequestId == reservation.RequestId && row.LeaseId == reservation.LeaseId && row.State == "Reserved" &&
                (!supported || row.LeaseUntil > now))
            .ExecuteUpdateAsync(update => update
                .SetProperty(row => row.State, supported ? "Consumed" : "Released")
                .SetProperty(row => row.SnapshotId, supported ? outcome!.SnapshotId : null)
                .SetProperty(row => row.UpdatedAt, now), ct);
        if (affected == 1 && supported && outcome!.SnapshotId is null)
            memory.Set((user, reservation.RequestId), outcome.Response!, TimeSpan.FromMinutes(15));
        return affected == 1;
    }

    internal async Task<AreaMarketEstimateResponse?> ReplayAsync(Guid user, ValuationReservation reservation,
        AreaMarketEstimateRequest request, CancellationToken ct)
    {
        if (reservation.SnapshotId is not { } snapshotId)
            return memory.TryGetValue<AreaMarketEstimateResponse>((user, reservation.RequestId), out var local) ? local : null;
        var json = await Db.ValuationSnapshots.AsNoTracking()
            .Where(snapshot => snapshot.ValuationId == snapshotId).Select(snapshot => snapshot.ResponseJson)
            .FirstOrDefaultAsync(ct);
        if (json is null) return null;
        var response = JsonSerializer.Deserialize<AreaMarketEstimateResponse>(json, Json);
        if (response is not null)
        {
            response.SelectedLocation.Latitude = request.Latitude;
            response.SelectedLocation.Longitude = request.Longitude;
        }
        return response;
    }
}
