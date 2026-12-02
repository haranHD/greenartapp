namespace Greenart.Api.Models;

public enum EnquiryStatus
{
    Submitted = 1,
    Contacted = 2,
    Closed = 3,
    Spam = 4
}

public sealed class ListingFavouriteEntity
{
    public Guid UserId { get; set; }
    public Guid ListingId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class ListingEnquiryEntity
{
    public Guid Id { get; set; }
    public Guid ListingId { get; set; }
    public Guid BuyerUserId { get; set; }
    public decimal? OfferedPriceTotal { get; set; }
    public string Message { get; set; } = string.Empty;
    public EnquiryStatus Status { get; set; } = EnquiryStatus.Submitted;
    public bool ShareContact { get; set; } = true;
    public DateTime SubmittedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
