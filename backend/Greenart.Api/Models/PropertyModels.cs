using NetTopologySuite.Geometries;

namespace Greenart.Api.Models;

public enum ListingStatus
{
    Draft = 0,
    PendingReview = 1,
    Active = 2,
    Rejected = 3,
    Sold = 4,
    Archived = 5,
    NeedsChanges = 6,
    Suspended = 7
}

public enum ListingSaleStatus
{
    Available = 0,
    Sold = 1,
    Unpublished = 2,
    Archived = 3
}

public enum PropertyAreaUnit
{
    Cents = 0,
    Acres = 1,
    SquareFeet = 2
}

public enum LandUsage
{
    Residential = 0,
    Commercial = 1,
    AgriculturalDry = 2,
    AgriculturalWet = 3,
    Industrial = 4
}

public enum ListingMediaKind
{
    Photo = 0,
    VerificationDocument = 1
}

public sealed class ListingFeatures
{
    public string? RoadAccess { get; set; }
    public decimal? RoadWidthFeet { get; set; }
    public decimal? RoadFrontageFeet { get; set; }
    public bool? WaterAvailable { get; set; }
    public bool? ElectricityAvailable { get; set; }
    public bool? Fenced { get; set; }
    public string? PlotDimensions { get; set; }
    public string? ApprovalDetails { get; set; }
}

public sealed class ListingCoordinates
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
}

public sealed class MarketplaceListingEntity
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public Guid SellerId { get; set; }
    public string Locality { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string State { get; set; } = "Tamil Nadu";
    public string? Taluk { get; set; }
    public string? StreetAddress { get; set; }
    public string? SurveyNumber { get; set; }
    public string? Village { get; set; }
    public string? Landmark { get; set; }
    public string? LandClassification { get; set; }
    public string? SellerRelationship { get; set; }

    public Point Location { get; set; } = new Point(0, 0) { SRID = 4326 };
    public bool HasExactLocation { get; set; } = true;
    public ListingCoordinates Coordinates { get; set; } = new();
    public ListingFeatures Features { get; set; } = new();

    public LandUsage LandUsage { get; set; } = LandUsage.Residential;
    public decimal? EnteredArea { get; set; }
    public PropertyAreaUnit? EnteredAreaUnit { get; set; } = PropertyAreaUnit.Cents;
    public decimal ExtentCent { get; set; }
    public decimal ExtentSqFt { get; set; }

    public decimal? OriginalAskingPrice { get; set; }
    public decimal AskingPriceTotal { get; set; }
    public decimal AskingRatePerCent { get; set; }
    public decimal AskingRatePerSqFt { get; set; }
    public bool Negotiable { get; set; }
    public string? PricingNotes { get; set; }

    public decimal? GuidelineRatePerCent { get; set; }
    public decimal? GuidelineRatePerSqFt { get; set; }
    public decimal? EstimatedMarketMedianPerCent { get; set; }

    public string? ParcelFingerprint { get; set; }
    public Guid? CreationRequestId { get; set; }
    public int Version { get; set; } = 1;

    public ListingStatus Status { get; set; } = ListingStatus.Draft;
    public ListingSaleStatus SaleStatus { get; set; } = ListingSaleStatus.Available;
    public string? RejectionReason { get; set; }
    public string? ModerationNotes { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public Guid? ReviewedSellerApplicationId { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public UserEntity? Seller { get; set; }
}

public sealed class ListingMediaEntity
{
    public Guid Id { get; set; }
    public Guid ListingId { get; set; }
    public ListingMediaKind Kind { get; set; } = ListingMediaKind.Photo;
    public string ContentType { get; set; } = "image/jpeg";
    public bool IsCover { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class ListingMediaBlobEntity
{
    public Guid MediaId { get; set; }
    public byte[] Content { get; set; } = [];
}

public sealed class ListingPriceChangeEntity
{
    public Guid Id { get; set; }
    public Guid ListingId { get; set; }
    public Guid ChangedByUserId { get; set; }
    public decimal PreviousPrice { get; set; }
    public decimal NewPrice { get; set; }
    public DateTime ChangedAtUtc { get; set; }
}

public sealed class ListingModerationChangeEntity
{
    public Guid Id { get; set; }
    public Guid ListingId { get; set; }
    public Guid ActorUserId { get; set; }
    public ListingStatus PreviousStatus { get; set; }
    public ListingStatus NewStatus { get; set; }
    public int ListingVersion { get; set; }
    public string? Reason { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
