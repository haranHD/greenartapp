using Greenart.Api.Models;

namespace Greenart.Api.Contracts.Requests;

public sealed class CreateEnquiryRequest
{
    public string Message { get; set; } = string.Empty;
    public decimal? OfferedPriceTotal { get; set; }
    public bool ShareContact { get; set; } = true;
}

public sealed class UpdateEnquiryStatusRequest
{
    public EnquiryStatus Status { get; set; }
}
