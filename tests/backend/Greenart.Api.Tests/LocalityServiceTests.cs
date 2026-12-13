using Greenart.Api.Services.Location;
using Xunit;

namespace Greenart.Api.Tests;

public sealed class LocalityServiceTests
{
    [Fact]
    public void DedicatedLocationKeysOverrideSharedKey()
    {
        var options = new Greenart.Api.Configuration.GoogleMapsOptions { ApiKey = "shared" };
        Assert.Equal("shared", options.GeocodingKey);
        Assert.Equal("shared", options.PlacesKey);
        options.GeocodingApiKey = "geocode";
        options.PlacesApiKey = "places";
        Assert.Equal("geocode", options.GeocodingKey);
        Assert.Equal("places", options.PlacesKey);
    }

    [Fact]
    public void ParseAutocompleteResponse_ExtractsSuggestions()
    {
        const string json = """
        {
          "suggestions": [
            {
              "placePrediction": {
                "placeId": "ChIJ_test_123",
                "text": { "text": "Bhavani, Tamil Nadu, India" },
                "structuredFormat": {
                  "mainText": { "text": "Bhavani" },
                  "secondaryText": { "text": "Tamil Nadu, India" }
                },
                "types": ["locality", "political"]
              }
            }
          ]
        }
        """;

        var items = LocalityService.ParseAutocompleteResponse(json);

        var item = Assert.Single(items);
        Assert.Equal("ChIJ_test_123", item.PlaceId);
        Assert.Equal("Bhavani", item.MainText);
        Assert.Equal("Tamil Nadu, India", item.SecondaryText);
        Assert.Equal("Bhavani, Tamil Nadu, India", item.FullText);
        Assert.Contains("locality", item.Types);
    }

    [Fact]
    public void ParsePlaceDetailsResponse_ExtractsCoordinatesAndComponents()
    {
        const string json = """
        {
          "id": "ChIJ_test_123",
          "displayName": { "text": "Bhavani" },
          "formattedAddress": "Bhavani, Tamil Nadu 638301, India",
          "location": { "latitude": 11.4470564, "longitude": 77.6839768 },
          "addressComponents": [
            { "longText": "Bhavani", "types": ["locality", "political"] },
            { "longText": "Erode", "types": ["administrative_area_level_2", "political"] },
            { "longText": "Tamil Nadu", "types": ["administrative_area_level_1", "political"] },
            { "longText": "India", "types": ["country", "political"] }
          ]
        }
        """;

        var details = LocalityService.ParsePlaceDetailsResponse(json, "ChIJ_test_123");

        Assert.NotNull(details);
        Assert.Equal("ChIJ_test_123", details.PlaceId);
        Assert.Equal(11.4470564, details.Latitude);
        Assert.Equal(77.6839768, details.Longitude);
        Assert.Equal("Bhavani", details.Locality);
        Assert.Equal("Erode", details.District);
        Assert.Equal("Tamil Nadu", details.State);
        Assert.Equal("India", details.Country);
    }

    [Fact]
    public void ParseForwardGeocodingResponse_ExtractsCoordinatesAndComponents()
    {
        const string json = """
        {
          "status": "OK",
          "results": [
            {
              "place_id": "ChIJ_geo_1",
              "formatted_address": "Bhavani, Tamil Nadu 638301, India",
              "geometry": { "location": { "lat": 11.4470564, "lng": 77.6839768 } },
              "address_components": [
                { "long_name": "Bhavani", "types": ["locality", "political"] },
                { "long_name": "Erode", "types": ["administrative_area_level_2", "political"] },
                { "long_name": "Tamil Nadu", "types": ["administrative_area_level_1", "political"] },
                { "long_name": "India", "types": ["country", "political"] }
              ]
            }
          ]
        }
        """;

        var details = LocalityService.ParseForwardGeocodingResponse(json, "Bhavani");

        Assert.NotNull(details);
        Assert.Equal("ChIJ_geo_1", details.PlaceId);
        Assert.Equal("Bhavani", details.Locality);
        Assert.Equal("Erode", details.District);
        Assert.Equal("Tamil Nadu", details.State);
        Assert.Equal("India", details.Country);
    }
}
