using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Greenart.Api.Models;

[Table("valuation_usage_settings", Schema = "public")]
public sealed class ValuationUsageSettings
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("free_allowance")] public int FreeAllowance { get; set; }
    [Column("paid_allowance")] public int PaidAllowance { get; set; }
    [Column("daily_paid_cap")] public int DailyPaidCap { get; set; }
    [Column("premium_additional_allowance")] public int PremiumAdditionalAllowance { get; set; } = 5;
    [Column("premium_checkout_enabled")] public bool PremiumCheckoutEnabled { get; set; }
    [Column("premium_enabled")] public bool PremiumEnabled { get; set; }
    [Column("extra_searches_enabled")] public bool ExtraSearchesEnabled { get; set; } = true;
    [Column("broker_cards_enabled")] public bool BrokerCardsEnabled { get; set; }
    [Column("enabled")] public bool Enabled { get; set; }
    [Column("android_product")] public string? AndroidProduct { get; set; }
    [Column("ios_product")] public string? IosProduct { get; set; }
    [ConcurrencyCheck, Column("revision")] public int Revision { get; set; }
}

[Table("valuation_usage_requests", Schema = "public")]
public sealed class ValuationUsageRequest
{
    [Column("user_id")] public Guid UserId { get; set; }
    [Column("request_id")] public Guid RequestId { get; set; }
    [Column("usage_date")] public DateOnly UsageDate { get; set; }
    [Column("fingerprint")] public string Fingerprint { get; set; } = "";
    [Column("state")] public string State { get; set; } = "";
    [Column("paid")] public bool Paid { get; set; }
    [Column("lease_id")] public Guid LeaseId { get; set; }
    [Column("lease_until")] public DateTimeOffset LeaseUntil { get; set; }
    [Column("snapshot_id")] public Guid? SnapshotId { get; set; }
    [Column("created_at")] public DateTimeOffset CreatedAt { get; set; }
    [Column("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
}

[Table("valuation_day_passes", Schema = "public")]
public sealed class ValuationDayPass
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("user_id")] public Guid UserId { get; set; }
    [Column("provider")] public string Provider { get; set; } = "";
    [Column("product")] public string Product { get; set; } = "";
    [Column("reference")] public string Reference { get; set; } = "";
    [Column("protected_reference")] public string ProtectedReference { get; set; } = "";
    [Column("needs_finish")] public bool NeedsFinish { get; set; }
    [Column("state")] public string State { get; set; } = "";
    [Column("allowance")] public int Allowance { get; set; }
    [Column("amount_minor")] public long? AmountMinor { get; set; }
    [Column("currency")] public string? Currency { get; set; }
    [Column("purchased_at")] public DateTimeOffset PurchasedAt { get; set; }
    [Column("expires_at")] public DateTimeOffset ExpiresAt { get; set; }
    [Column("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
}

[Table("valuation_usage_audit", Schema = "public")]
public sealed class ValuationUsageAudit
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("actor_id")] public Guid ActorId { get; set; }
    [Column("action")] public string Action { get; set; } = "";
    [Column("detail")] public string Detail { get; set; } = "";
    [Column("created_at")] public DateTimeOffset CreatedAt { get; set; }
}

[Table("valuation_checkout_holds", Schema = "public")]
public sealed class ValuationCheckoutHold
{
    [Key, Column("user_id")] public Guid UserId { get; set; }
    [Column("hold_id")] public Guid HoldId { get; set; }
    [Column("provider")] public string Provider { get; set; } = "";
    [Column("product")] public string Product { get; set; } = "";
    [Column("expires_at")] public DateTimeOffset ExpiresAt { get; set; }
}
