using Greenart.Api.Models;

namespace Greenart.Api.Contracts.Responses;

public sealed class SellerApplicationDto
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public SellerApplicationDetails Details { get; set; } = new();
    public SellerStatus Status { get; set; }
    public string? ApplicantFeedback { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public int Version { get; set; }
}

public sealed class SellerStatusDto
{
    public SellerStatus Status { get; set; } = SellerStatus.NotApplied;
    public SellerApplicationDto? Application { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public DateTime? SuspendedAtUtc { get; set; }
    public string? SuspensionReason { get; set; }
}

public sealed class SellerApplicationQueueItemDto
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public SellerType SellerType { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public SellerStatus Status { get; set; }
    public int Version { get; set; }
}

public sealed class SellerApplicationQueueResponse
{
    public int Page { get; set; }
    public int PageSize { get; set; }
    public bool HasMore { get; set; }
    public List<SellerApplicationQueueItemDto> Items { get; set; } = [];
}

public sealed class SellerApplicationDetailResponse
{
    public SellerApplicationDto Application { get; set; } = new();
    public SellerStatus? SellerStatus { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public string? ReviewNotes { get; set; }
    public string? SuspensionReason { get; set; }
}
