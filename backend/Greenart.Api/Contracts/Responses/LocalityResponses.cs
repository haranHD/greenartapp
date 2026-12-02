namespace Greenart.Api.Contracts.Responses;

public sealed class LocalitySuggestionDto
{
    public string PlaceId { get; set; } = string.Empty;
    public string MainText { get; set; } = string.Empty;
    public string SecondaryText { get; set; } = string.Empty;
    public string FullText { get; set; } = string.Empty;
    public List<string> Types { get; set; } = [];
}

public sealed class LocalityDetailsDto
{
    public string PlaceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string FormattedAddress { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string Locality { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
}
