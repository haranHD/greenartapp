using System.Text.Json.Serialization;
using Greenart.Api.Models;

namespace Greenart.Api.Contracts.Responses;

public sealed class DistributionItemDto
{
    public string Label { get; set; } = string.Empty;
    public int Count { get; set; }
}

public sealed class RecentCustomerDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public AccountStatus AccountStatus { get; set; }
    public bool IsSellerVerified { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class RecentPropertySummaryDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Locality { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public ListingStatus Status { get; set; }
    public decimal AskingPriceTotal { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class RecentEnquirySummaryDto
{
    public Guid Id { get; set; }
    public string ListingTitle { get; set; } = string.Empty;
    public string BuyerName { get; set; } = string.Empty;
    public EnquiryStatus Status { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
}

public sealed class AdminDashboardSummaryResponse
{
    public int TotalCustomers { get; set; }
    public int ActiveCustomers { get; set; }
    public int VerifiedSellers { get; set; }
    public int PendingSellerApplications { get; set; }
    public int SuspendedSellers { get; set; }

    public int TotalProperties { get; set; }
    public int PublishedProperties { get; set; }
    public int PendingPropertyApprovals { get; set; }
    public int RejectedProperties { get; set; }
    public int SoldProperties { get; set; }

    public int TotalEnquiries { get; set; }
    public int OpenEnquiries { get; set; }

    public List<DistributionItemDto> CategoryDistribution { get; set; } = [];
    public List<DistributionItemDto> DistrictDistribution { get; set; } = [];
    public List<DistributionItemDto> StatusDistribution { get; set; } = [];

    public List<RecentCustomerDto> RecentCustomers { get; set; } = [];
    public List<SellerApplicationQueueItemDto> RecentSellerApplications { get; set; } = [];
    public List<RecentPropertySummaryDto> RecentProperties { get; set; } = [];
    public List<RecentEnquirySummaryDto> RecentEnquiries { get; set; } = [];
}

public sealed class AdminUserItemDto
{
    public Guid Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter<UserRole>))]
    public UserRole Role { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter<AccountStatus>))]
    public AccountStatus AccountStatus { get; set; }
    public bool IsEmailVerified { get; set; }
    public bool IsSellerVerified { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter<SellerType>))]
    public SellerType SellerType { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? LastLoginAtUtc { get; set; }
    public bool HasPassword { get; set; }
    public bool HasGoogleAuth { get; set; }
    public int PropertyCount { get; set; }
    public int EnquiryCount { get; set; }
}

public sealed class AdminAuditEntryDto
{
    public string Id { get; set; } = string.Empty;
    public DateTime TimestampUtc { get; set; }
    public Guid? ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string? PreviousStatus { get; set; }
    public string? NewStatus { get; set; }
    public string? Detail { get; set; }
}
