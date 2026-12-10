using System.Text.Json.Serialization;
using Greenart.Api.Models;

namespace Greenart.Api.Contracts.Requests;

public sealed class PropertyUpsertRequest
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public LandUsage LandUsage { get; set; } = LandUsage.Residential;
    public decimal Area { get; set; }
    public PropertyAreaUnit AreaUnit { get; set; } = PropertyAreaUnit.Cents;
    public decimal AskingPriceTotal { get; set; }
    public bool Negotiable { get; set; }
    public string? PricingNotes { get; set; }

    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string Locality { get; set; } = string.Empty;
    public string? Village { get; set; }
    public string? Taluk { get; set; }
    public string District { get; set; } = string.Empty;
    public string? State { get; set; }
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

    public Guid? CreationRequestId { get; set; }
    public bool SavePrivately { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ModeratePropertyRequest
{
    [JsonConverter(typeof(JsonStringEnumConverter<ListingStatus>))]
    public ListingStatus Decision { get; set; }
    public string? Reason { get; set; }
    public string? Notes { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class UpdateSaleStatusRequest
{
    [JsonConverter(typeof(JsonStringEnumConverter<ListingSaleStatus>))]
    public ListingSaleStatus SaleStatus { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ReorderPropertyMediaRequest
{
    public Guid? CoverMediaId { get; set; }
    public List<Guid>? OrderedPhotoIds { get; set; }
}
