using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Greenart.Api.Models;

[Table("user_memberships")]
public sealed class UserMembership
{
    [Key, Column("user_id")] public Guid UserId { get; set; }
    [Column("tier")] public string Tier { get; set; } = "Free";
    [Column("status")] public string Status { get; set; } = "Active";
    [Column("activated_at")] public DateTimeOffset ActivatedAt { get; set; }
    [Column("expires_at")] public DateTimeOffset? ExpiresAt { get; set; }
    [Column("source")] public string Source { get; set; } = "Registration";
    [Column("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
}

[Table("membership_history")]
public sealed class MembershipEvent
{
    [Key, Column("id")] public Guid Id { get; set; } = Guid.NewGuid();
    [Column("user_id")] public Guid? UserId { get; set; }
    [Column("actor_id")] public Guid? ActorId { get; set; }
    [Column("source")] public string Source { get; set; } = "";
    [Column("action")] public string Action { get; set; } = "";
    [Column("detail")] public string Detail { get; set; } = "";
    [Column("recorded_at")] public DateTimeOffset RecordedAt { get; set; }
}

[Table("membership_plans")]
public sealed class MembershipPlan
{
    [Key, Column("tier")] public string Tier { get; set; } = "";
    [Column("model")] public string Model { get; set; } = "";
    [Column("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
}
