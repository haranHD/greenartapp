using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Greenart.Api.Models;

[Table("premium_subscriptions", Schema = "public")]
public sealed class PremiumSubscription
{
    [Key, Column("reference")] public string Reference { get; set; } = "";
    [Column("user_id")] public Guid UserId { get; set; }
    [Column("product")] public string Product { get; set; } = "";
    [Column("protected_token")] public string ProtectedToken { get; set; } = "";
    [Column("state")] public string State { get; set; } = "";
    [Column("starts_at")] public DateTimeOffset? StartsAt { get; set; }
    [Column("expires_at")] public DateTimeOffset? ExpiresAt { get; set; }
    [Column("order_reference")] public string? OrderReference { get; set; }
    [Column("auto_renews")] public bool AutoRenews { get; set; }
    [Column("superseded")] public bool Superseded { get; set; }
    [Column("replaces_reference")] public string? ReplacesReference { get; set; }
    [Column("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
}

[Table("premium_subscription_events", Schema = "public")]
public sealed class PremiumSubscriptionEvent
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("reference")] public string Reference { get; set; } = "";
    [Column("state")] public string State { get; set; } = "";
    [Column("expires_at")] public DateTimeOffset? ExpiresAt { get; set; }
    [Column("order_reference")] public string? OrderReference { get; set; }
    [Column("auto_renews")] public bool AutoRenews { get; set; }
    [Column("recorded_at")] public DateTimeOffset RecordedAt { get; set; }
}

[Table("premium_broker_profiles", Schema = "public")]
public sealed class PremiumBrokerProfile
{
    [Key, Column("user_id")] public Guid UserId { get; set; }
    [Column("broker_id")] public Guid BrokerId { get; set; }
    [Column("broker_name")] public string BrokerName { get; set; } = "";
    [Column("business_name")] public string BusinessName { get; set; } = "";
    [Column("operating_location")] public string OperatingLocation { get; set; } = "";
    [Column("business_description")] public string? BusinessDescription { get; set; }
    [Column("public_phone")] public string? PublicPhone { get; set; }
    [Column("photo_url")] public string? PhotoUrl { get; set; }
    [Column("suspended")] public bool Suspended { get; set; }
    [Column("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
}

[Table("premium_subscription_orders", Schema = "public")]
public sealed class PremiumSubscriptionOrder
{
    [Key, Column("order_reference")] public string OrderReference { get; set; } = "";
    [Column("reference")] public string Reference { get; set; } = "";
    [Column("state")] public string State { get; set; } = "";
    [Column("amount_minor")] public long? AmountMinor { get; set; }
    [Column("currency")] public string? Currency { get; set; }
    [Column("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
}
