using Greenart.Api.Models;

namespace Greenart.Api.Contracts.Requests;

public sealed class SellerApplicationRequest
{
    public string ApplicantName { get; set; } = string.Empty;
    public SellerType SellerType { get; set; } = SellerType.IndividualOwner;
    public string ContactInformation { get; set; } = string.Empty;
    public string OperatingDistrict { get; set; } = string.Empty;
    public string? OperatingLocality { get; set; }
    public string? BusinessDetails { get; set; }
    public string? AuthorisationInformation { get; set; }
    public bool DeclaresAccuracy { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ReviewSellerApplicationRequest
{
    public SellerStatus Decision { get; set; }
    public string? ApplicantFeedback { get; set; }
    public string? ReviewNotes { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class SuspendSellerRequest
{
    public string Reason { get; set; } = string.Empty;
}
