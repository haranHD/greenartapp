using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Valuation;
using Greenart.Api.Services.Payments;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Services.Memberships;

// A future provider adapter must verify the provider assertion before producing an entitlement.
public interface IMembershipBillingProvider
{
    string Provider { get; }
    Task<VerifiedEntitlement?> VerifyAsync(Guid account, string productId, string assertion, CancellationToken ct);
}
public record VerifiedEntitlement(string Reference, DateTimeOffset StartsAt, DateTimeOffset? ExpiresAt);
public record MembershipPolicy(bool Development);
public record PlanSettings(int FreeAllowance, int PremiumAdditionalAllowance, bool ExtraSearchesEnabled,
    bool BrokerCardsEnabled, string Model, int Revision);
public record Simulation(string State, DateTimeOffset? ExpiresAt);
public sealed class Member
{
    public Guid UserId { get; set; }
    public string FullName { get; set; } = "";
    public string? Phone { get; set; }
    public string Email { get; set; } = "";
    public string Tier { get; set; } = "";
    public string Status { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTimeOffset ActivatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public int Searches { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped] public bool Premium => Tier == "Premium" && Status == "Active";
}

public sealed class MembershipAccessService(GreenartDbContext db, MembershipPolicy policy)
{
    // Project one authoritative row per account, including existing verified subscriptions.
    public IQueryable<Member> Accounts(DateTimeOffset now)
    {
        var today = ValuationUsageService.UsageDate(now);
        return db.Database.SqlQuery<Member>($"""
            SELECT u.id AS "UserId", u.full_name AS "FullName", u.phone_number AS "Phone", u.email AS "Email",
                CASE WHEN s.reference IS NOT NULL THEN 'Premium' ELSE coalesce(m.tier,'Free') END AS "Tier",
                CASE WHEN s.state='Revoked' THEN 'Revoked'
                     WHEN s.state='Expired' OR s.expires_at <= {now} THEN 'Expired'
                     WHEN s.reference IS NOT NULL THEN 'Active'
                     WHEN m.status='Active' AND m.expires_at <= {now} THEN 'Expired'
                     WHEN m.activated_at > {now} THEN 'Scheduled' ELSE coalesce(m.status,'Active') END AS "Status",
                CASE WHEN s.reference IS NOT NULL THEN 'Existing subscription' ELSE coalesce(m.source,'Registration') END AS "Source",
                coalesce(s.starts_at,m.activated_at,u.created_at_utc) AS "ActivatedAt",
                CASE WHEN s.reference IS NOT NULL THEN s.expires_at ELSE m.expires_at END AS "ExpiresAt",
                (SELECT count(*)::int FROM valuation_usage_requests r WHERE r.user_id=u.id
                    AND r.usage_date={today} AND r.state='Consumed') AS "Searches"
            FROM users u LEFT JOIN user_memberships m ON m.user_id=u.id AND (m.source <> 'Development' OR {policy.Development})
            LEFT JOIN LATERAL (
                SELECT reference,starts_at,expires_at,state FROM premium_subscriptions p
                WHERE p.user_id=u.id AND NOT p.superseded AND p.starts_at <= {now}
                  AND ((p.state IN ('Active','Grace','Cancelled') AND p.expires_at > {now}
                        AND (SELECT premium_enabled FROM valuation_usage_settings WHERE id=1))
                    OR (coalesce(m.source,'Registration') IN ('Registration','Migration')
                        AND (p.state IN ('Revoked','Expired') OR
                            (p.state IN ('Active','Grace','Cancelled') AND p.expires_at <= {now}))))
                ORDER BY (p.state IN ('Active','Grace','Cancelled') AND p.expires_at > {now}) DESC NULLS LAST,
                    p.updated_at DESC, p.reference LIMIT 1
            ) s ON true
            WHERE u.role='Customer'
            """);
    }

    public Task<Member?> Find(Guid id, DateTimeOffset now, CancellationToken ct) =>
        Accounts(now).SingleOrDefaultAsync(x => x.UserId == id, ct);

    public async Task<DateTimeOffset?> EffectiveExpiry(Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var member = await Find(id, now, ct);
        // Older usage and broker DTOs encode access as a non-null expiry.
        return member?.Premium == true ? member.ExpiresAt ?? DateTimeOffset.MaxValue : null;
    }
}

public static class FeaturePermissionService
{
    public static int Extra(ValuationUsageSettings settings, bool premium) =>
        premium && settings.ExtraSearchesEnabled ? settings.PremiumAdditionalAllowance : 0;
    public static object Permissions(ValuationUsageSettings settings, bool premium) => new {
        dailyLimit = settings.FreeAllowance + Extra(settings,premium),
        extraSearches = Extra(settings,premium) > 0,
        brokerCard = premium && settings.BrokerCardsEnabled
    };
}

public sealed class MembershipAuditService(GreenartDbContext db, TimeProvider clock)
{
    public void Record(Guid actor, Guid? user, string action, string detail) =>
        db.MembershipHistory.Add(new() { UserId=user, ActorId=actor, Action=action, Detail=detail,
            Source=user.HasValue ? "Development" : "Administration", RecordedAt=clock.GetUtcNow() });

    public IQueryable<MembershipEvent> Events(Guid? id) => db.MembershipHistory.AsNoTracking()
        .Where(e => e.UserId == id).OrderByDescending(e => e.RecordedAt);
}

public sealed class MembershipService(GreenartDbContext db, MembershipAccessService access, MembershipPolicy policy,
    MembershipAuditService audit, ValuationUsageService usage, TimeProvider clock, IConfiguration? config = null)
{
    public async Task<PlanSettings> Settings(CancellationToken ct)
    {
        var row = await usage.SettingsAsync(ct);
        var model = await db.MembershipPlans.Where(p => p.Tier=="Premium").Select(p => p.Model).SingleAsync(ct);
        return new(row.FreeAllowance,row.PremiumAdditionalAllowance,row.ExtraSearchesEnabled,row.BrokerCardsEnabled,model,row.Revision);
    }

    private object PlansFor(ValuationUsageSettings s) => new {
        free = FeaturePermissionService.Permissions(s,false), premium = FeaturePermissionService.Permissions(s,true),
        billingAvailable=false, stores = MembershipStores.Catalog(config) };

    public async Task<object> Plans(CancellationToken ct) =>
        PlansFor((await usage.UsageSettingsAsync(ct)).Settings);

    private async Task<Member?> LegacyMember(Guid id, bool premiumEnabled, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = ValuationUsageService.UsageDate(now);
        var account = await db.Users.Where(u => u.Id == id && u.Role == UserRole.Customer)
            .Select(u => new { u.FullName, u.Email, u.PhoneNumber, u.CreatedAtUtc,
                Searches = db.ValuationUsageRequests.Count(r => r.UserId == id &&
                    r.UsageDate == today && r.State == "Consumed") }).SingleOrDefaultAsync(ct);
        if (account == null) return null;
        var subscription = premiumEnabled ? await PremiumEntitlements.Active(db, now)
            .Where(p => p.UserId == id).OrderByDescending(p => p.ExpiresAt)
            .Select(p => new { p.StartsAt, p.ExpiresAt }).FirstOrDefaultAsync(ct) : null;
        return new Member {
            UserId=id, FullName=account.FullName, Email=account.Email, Phone=account.PhoneNumber,
            Tier=subscription == null ? "Free" : "Premium", Status="Active",
            Source=subscription == null ? "Registration" : "Existing subscription",
            ActivatedAt=subscription?.StartsAt ?? account.CreatedAtUtc, ExpiresAt=subscription?.ExpiresAt,
            Searches=account.Searches
        };
    }

    public async Task<object?> Details(Guid id, CancellationToken ct, bool featuresOnly = false)
    {
        var (settings, legacy) = await usage.UsageSettingsAsync(ct);
        var member = legacy ? await LegacyMember(id, settings.PremiumEnabled, ct)
            : await access.Find(id,clock.GetUtcNow(),ct);
        if (member == null) return null;
        var features = FeaturePermissionService.Permissions(settings,member.Premium);
        if (featuresOnly) return features;
        return new { member, features, plans=PlansFor(settings),
            history=legacy ? Array.Empty<object>() : await audit.Events(id).Select(e=>new { e.Action,e.Source,e.RecordedAt,e.Detail }).Take(100).ToArrayAsync(ct) };
    }

    public async Task<bool> Configure(Guid actor, PlanSettings input, CancellationToken ct)
    {
        var row = await db.ValuationUsageSettings.SingleAsync(ct);
        if (row.Revision != input.Revision) return false;
        var plan = await db.MembershipPlans.SingleAsync(p=>p.Tier=="Premium",ct);
        row.FreeAllowance=input.FreeAllowance;
        row.PremiumAdditionalAllowance=input.PremiumAdditionalAllowance;
        row.ExtraSearchesEnabled=input.ExtraSearchesEnabled;
        row.BrokerCardsEnabled=input.BrokerCardsEnabled;
        row.Revision++;
        plan.Model=input.Model;
        plan.UpdatedAt=clock.GetUtcNow();
        audit.Record(actor,null,"Plan and permissions updated",System.Text.Json.JsonSerializer.Serialize(input));
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateConcurrencyException) { return false; }
    }

    public async Task<bool> Simulate(Guid actor, Guid user, Simulation input, CancellationToken ct)
    {
        if (!policy.Development || input.State is not ("Free" or "Active" or "Expired" or "Revoked")) return false;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await usage.LockUserAsync(user,ct);
        var now = clock.GetUtcNow();
        var current = await access.Find(user,now,ct);
        if (current == null || current.Source == "Provider" || (current.Source == "Existing subscription" && current.Premium) ||
            (input.State=="Active" && input.ExpiresAt <= now)) return false;
        var row = await db.Memberships.SingleAsync(x=>x.UserId==user,ct);
        row.Tier=input.State=="Free" ? "Free" : "Premium";
        row.Status=input.State=="Free" ? "Active" : input.State;
        row.Source="Development";
        row.ActivatedAt=row.UpdatedAt=now;
        row.ExpiresAt=input.State=="Active" ? input.ExpiresAt?.ToUniversalTime() : input.State=="Free" ? null : now;
        audit.Record(actor,user,input.State,$"Development simulation from {current.Tier} / {current.Status}. Expiry {row.ExpiresAt:O}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}

// Product metadata never confers entitlement. Phase 1 remains read-only.
public sealed record MembershipStore(string Provider, string? ProductId, string Proof, bool CheckoutAvailable = false);
public static class MembershipStores
{
    public static MembershipStore[] Catalog(IConfiguration? config) =>
    [
        new("android", config?["PLAY_PREMIUM_PRODUCT"]?.Trim(), "purchaseToken"),
        new("ios", config?["APPLE_PREMIUM_PRODUCT"]?.Trim(), "signedTransaction")
    ];
}
