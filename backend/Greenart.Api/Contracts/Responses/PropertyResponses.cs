using Greenart.Api.Models;

namespace Greenart.Api.Contracts.Responses;

public sealed class PropertyMediaDto
{
    public Guid Id { get; set; }
    public ListingMediaKind Kind { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public bool IsCover { get; set; }
    public int SortOrder { get; set; }
    public string Url { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class PublicPropertyDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public LandUsage LandUsage { get; set; }
    public decimal ExtentCent { get; set; }
    public decimal ExtentSqFt { get; set; }
    public decimal AskingPriceTotal { get; set; }
    public decimal AskingRatePerCent { get; set; }
    public decimal AskingRatePerSqFt { get; set; }
    public decimal AskingRatePerAcre { get; set; }
    public bool Negotiable { get; set; }

    public string State { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string? Taluk { get; set; }
    public string Locality { get; set; } = string.Empty;
    public string? Village { get; set; }
    public double ApproximateLatitude { get; set; }
    public double ApproximateLongitude { get; set; }

    public string? RoadAccess { get; set; }
    public decimal? RoadWidthFeet { get; set; }
    public bool WaterAvailable { get; set; }
    public bool ElectricityAvailable { get; set; }
    public bool Fenced { get; set; }
    public string? PlotDimensions { get; set; }
    public string? ApprovalDetails { get; set; }

    public string SellerDisplayName { get; set; } = string.Empty;
    public SellerType SellerType { get; set; }
    public bool IsSellerVerified { get; set; }
    public string? CoverPhotoUrl { get; set; }
    public List<PropertyMediaDto> Photos { get; set; } = [];
    public DateTime? PublishedAtUtc { get; set; }
    public double? DistanceMeters { get; set; }
}

public sealed class SellerPropertyDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public LandUsage LandUsage { get; set; }
    public decimal EnteredArea { get; set; }
    public PropertyAreaUnit EnteredAreaUnit { get; set; }
    public decimal ExtentCent { get; set; }
    public decimal ExtentSqFt { get; set; }
    public decimal AskingPriceTotal { get; set; }
    public decimal AskingRatePerCent { get; set; }
    public decimal AskingRatePerSqFt { get; set; }
    public decimal AskingRatePerAcre { get; set; }
    public bool Negotiable { get; set; }
    public string? PricingNotes { get; set; }

    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string Locality { get; set; } = string.Empty;
    public string? Village { get; set; }
    public string? Taluk { get; set; }
    public string District { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string? StreetAddress { get; set; }
    public string? Landmark { get; set; }
    public string? SurveyNumber { get; set; }
    public string? LandClassification { get; set; }
    public string? SellerRelationship { get; set; }

    public string? RoadAccess { get; set; }
    public decimal? RoadWidthFeet { get; set; }
    public decimal? RoadFrontageFeet { get; set; }
    public bool WaterAvailable { get; set; }
    public bool ElectricityAvailable { get; set; }
    public bool Fenced { get; set; }
    public string? PlotDimensions { get; set; }
    public string? ApprovalDetails { get; set; }

    public ListingStatus Status { get; set; }
    public ListingSaleStatus SaleStatus { get; set; }
    public string? RejectionReason { get; set; }
    public string? ModerationNotes { get; set; }
    public int Version { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<PropertyMediaDto> Media { get; set; } = [];
}

public sealed class ModerationHistoryItemDto
{
    public ListingStatus PreviousStatus { get; set; }
    public ListingStatus NewStatus { get; set; }
    public int ListingVersion { get; set; }
    public string? Reason { get; set; }
    public string? Notes { get; set; }
    public Guid ActorUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class AdminPropertyDto
{
    public SellerPropertyDto Listing { get; set; } = new();
    public Guid SellerId { get; set; }
    public string SellerName { get; set; } = string.Empty;
    public string SellerEmail { get; set; } = string.Empty;
    public string? SellerPhone { get; set; }
    public SellerType SellerType { get; set; }
    public bool IsSellerVerified { get; set; }
    public SellerStatus SellerStatus { get; set; }
    public List<ModerationHistoryItemDto> ModerationHistory { get; set; } = [];
}

public sealed class PagedResponse<T>
{
    public int Page { get; set; }
    public int PageSize { get; set; }
    public bool HasMore { get; set; }
    public List<T> Items { get; set; } = [];
}
