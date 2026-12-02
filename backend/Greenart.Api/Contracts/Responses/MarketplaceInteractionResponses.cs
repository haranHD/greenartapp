using Greenart.Api.Models;

namespace Greenart.Api.Contracts.Responses;

public sealed class FavouriteListingDto
{
    public Guid ListingId { get; set; }
    public DateTime SavedAtUtc { get; set; }
    public bool IsAvailable { get; set; }
    public ListingStatus ListingStatus { get; set; }
    public ListingSaleStatus SaleStatus { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Locality { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public LandUsage LandUsage { get; set; }
    public decimal ExtentCent { get; set; }
    public decimal AskingPriceTotal { get; set; }
    public decimal AskingRatePerCent { get; set; }
    public string? CoverPhotoUrl { get; set; }
}

public sealed class EnquiryDto
{
    public Guid Id { get; set; }
    public Guid ListingId { get; set; }
    public string ListingTitle { get; set; } = string.Empty;
    public string ListingLocality { get; set; } = string.Empty;
    public string ListingDistrict { get; set; } = string.Empty;
    public ListingStatus ListingStatus { get; set; }
    public ListingSaleStatus ListingSaleStatus { get; set; }
    public Guid BuyerUserId { get; set; }
    public string BuyerName { get; set; } = string.Empty;
    public string? BuyerPhone { get; set; }
    public string? BuyerEmail { get; set; }
    public Guid SellerId { get; set; }
    public string SellerName { get; set; } = string.Empty;
    public decimal? OfferedPriceTotal { get; set; }
    public string Message { get; set; } = string.Empty;
    public EnquiryStatus Status { get; set; }
    public bool ShareContact { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class AdminEnquiryQueueResponse
{
    public int Page { get; set; }
    public int PageSize { get; set; }
    public bool HasMore { get; set; }
    public int TotalCount { get; set; }
    public int SubmittedCount { get; set; }
    public int ContactedCount { get; set; }
    public int ClosedCount { get; set; }
    public int SpamCount { get; set; }
    public List<EnquiryDto> Items { get; set; } = [];
}
