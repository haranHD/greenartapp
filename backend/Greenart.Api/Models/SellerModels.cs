namespace Greenart.Api.Models;

public enum SellerStatus
{
    NotApplied = 0,
    PendingReview = 1,
    NeedsInformation = 2,
    Approved = 3,
    Rejected = 4,
    Suspended = 5
}

public sealed class SellerApplicationDetails
{
    public string ApplicantName { get; set; } = string.Empty;
    public SellerType SellerType { get; set; } = SellerType.IndividualOwner;
    public string ContactInformation { get; set; } = string.Empty;
    public string OperatingDistrict { get; set; } = string.Empty;
    public string? OperatingLocality { get; set; }
    public string? BusinessDetails { get; set; }
    public string? AuthorisationInformation { get; set; }
    public bool DeclaresAccuracy { get; set; }
}

public sealed class SellerApplicationEntity
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public SellerApplicationDetails Details { get; set; } = new();
    public SellerStatus Status { get; set; } = SellerStatus.PendingReview;
    public string? ApplicantFeedback { get; set; }
    public string? ReviewNotes { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SellerProfileEntity
{
    public Guid UserId { get; set; }
    public Guid CurrentApplicationId { get; set; }
    public SellerStatus Status { get; set; } = SellerStatus.PendingReview;
    public DateTime? ApprovedAtUtc { get; set; }
    public DateTime? SuspendedAtUtc { get; set; }
    public string? SuspensionReason { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
