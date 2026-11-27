using System.Net;
using Greenart.Application.Common.Exceptions;
using Greenart.Application.Common.Interfaces;
using Greenart.Infrastructure.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace Greenart.Tests.Unit;

public class GeocodingServiceTests
{
    private sealed class TestHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responseFactory;
        public int CallCount { get; private set; }

        public TestHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
        {
            _responseFactory = responseFactory;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(_responseFactory(request));
        }
    }

    internal sealed class TestConfiguration : IConfiguration
    {
        private readonly Dictionary<string, string?> _data;
        public TestConfiguration(Dictionary<string, string?> data) => _data = data;
        public string? this[string key] { get => _data.TryGetValue(key, out var v) ? v : null; set => _data[key] = value; }
        public IEnumerable<IConfigurationSection> GetChildren() => Enumerable.Empty<IConfigurationSection>();
        public IChangeToken GetReloadToken() => new DummyChangeToken();
        public IConfigurationSection GetSection(string key) => new TestConfigurationSection(key, _data);
    }

    private sealed class TestConfigurationSection : IConfigurationSection
    {
        private readonly string _path;
        private readonly Dictionary<string, string?> _data;
        public TestConfigurationSection(string path, Dictionary<string, string?> data)
        {
            _path = path;
            _data = data;
        }
        public string? this[string key] { get => _data.TryGetValue($"{_path}:{key}", out var v) ? v : null; set => _data[$"{_path}:{key}"] = value; }
        public string Key => _path.Split(':').Last();
        public string Path => _path;
        public string? Value { get => _data.TryGetValue(_path, out var v) ? v : null; set => _data[_path] = value; }
        public IEnumerable<IConfigurationSection> GetChildren()
        {
            var prefix = _path + ":";
            return _data.Keys.Where(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Select(key => key[prefix.Length..].Split(':', 2)[0])
                .Distinct(StringComparer.OrdinalIgnoreCase).Select(GetSection);
        }
        public IChangeToken GetReloadToken() => new DummyChangeToken();
        public IConfigurationSection GetSection(string key) => new TestConfigurationSection($"{_path}:{key}", _data);
    }

    private sealed class DummyChangeToken : IChangeToken
    {
        public bool HasChanged => false;
        public bool ActiveChangeCallbacks => false;
        public IDisposable RegisterChangeCallback(Action<object?> callback, object? state) => new DummyDisposable();
    }
    private sealed class DummyDisposable : IDisposable { public void Dispose() { } }

    private static (IGeocodingService service, TestHttpMessageHandler handler) CreateService(
        HttpStatusCode statusCode,
        string responseContent,
        string apiKey = "test-api-key",
        Func<HttpRequestMessage, HttpResponseMessage>? responseFactory = null)
    {
        var handler = new TestHttpMessageHandler(responseFactory ?? (_ => new HttpResponseMessage
        {
            StatusCode = statusCode,
            Content = new StringContent(responseContent)
        }));

        var httpClient = new HttpClient(handler);
        var memoryCache = new MemoryCache(new MemoryCacheOptions());

        var configData = new Dictionary<string, string?>
        {
            { "GeocodingSettings:ApiKey", apiKey },
            { "GeocodingSettings:BaseUrl", "https://places.googleapis.com/v1" },
            { "GeocodingSettings:DefaultRegion", "in" }
        };
        var config = new TestConfiguration(configData);
        var logger = NullLogger<GooglePlacesGeocodingService>.Instance;

        var service = new GooglePlacesGeocodingService(httpClient, memoryCache, config, logger);
        return (service, handler);
    }

    [Fact]
    public async Task SearchLocalitiesAsync_WhenQueryTooShort_ReturnsEmptyWithoutHttpCall()
    {
        var (service, handler) = CreateService(HttpStatusCode.OK, "{}");

        var result = await service.SearchLocalitiesAsync("a");

        Assert.Empty(result);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task SearchLocalitiesAsync_WhenValidQuery_ReturnsParsedSuggestions()
    {
        var jsonResponse = """
        {
            "suggestions": [
                {
                    "placePrediction": {
                        "placeId": "ChIJwX20AtdpqTsRGZcB-4gbyis",
                        "text": { "text": "Bhavani, Tamil Nadu, India" },
                        "structuredFormat": {
                            "mainText": { "text": "Bhavani" },
                            "secondaryText": { "text": "Tamil Nadu, India" }
                        },
                        "types": ["locality", "political", "geocode"]
                    }
                }
            ]
        }
        """;

        var (service, _) = CreateService(HttpStatusCode.OK, jsonResponse);

        var result = await service.SearchLocalitiesAsync("bhavani");

        Assert.Single(result);
        Assert.Equal("ChIJwX20AtdpqTsRGZcB-4gbyis", result[0].PlaceId);
        Assert.Equal("Bhavani", result[0].MainText);
        Assert.Equal("Tamil Nadu, India", result[0].SecondaryText);
    }

    [Fact]
    public async Task SearchLocalitiesAsync_WhenHttpError_ReportsProviderFailureWithoutLeaking()
    {
        var (service, _) = CreateService(HttpStatusCode.Forbidden, "Forbidden");

        var error = await Assert.ThrowsAsync<GeocodingException>(() => service.SearchLocalitiesAsync("bhavani"));
        Assert.Equal(GeocodingFailure.PermissionDenied, error.Failure);
        Assert.DoesNotContain("test-api-key", error.Message);
    }

    [Fact]
    public async Task SearchLocalitiesAsync_CachesRepeatedQueries()
    {
        var jsonResponse = """
        {
            "suggestions": [
                {
                    "placePrediction": {
                        "placeId": "test_place_1",
                        "text": { "text": "Sulur, Tamil Nadu, India" },
                        "structuredFormat": {
                            "mainText": { "text": "Sulur" },
                            "secondaryText": { "text": "Tamil Nadu, India" }
                        }
                    }
                }
            ]
        }
        """;

        var (service, handler) = CreateService(HttpStatusCode.OK, jsonResponse);

        var first = await service.SearchLocalitiesAsync("sulur");
        var second = await service.SearchLocalitiesAsync("sulur");

        Assert.Single(first);
        Assert.Single(second);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task GetPlaceDetailsAsync_WhenValidResponse_ReturnsParsedDetails()
    {
        var jsonResponse = """
        {
            "id": "ChIJwX20AtdpqTsRGZcB-4gbyis",
            "formattedAddress": "Bhavani, Tamil Nadu, India",
            "displayName": { "text": "Bhavani" },
            "location": {
                "latitude": 11.4470564,
                "longitude": 77.6839768
            },
            "addressComponents": [
                { "longText": "Bhavani", "types": ["locality"] },
                { "longText": "Erode", "types": ["administrative_area_level_3"] },
                { "longText": "Tamil Nadu", "types": ["administrative_area_level_1"] },
                { "longText": "India", "types": ["country"] }
            ]
        }
        """;

        var (service, _) = CreateService(HttpStatusCode.OK, jsonResponse);

        var result = await service.GetPlaceDetailsAsync("ChIJwX20AtdpqTsRGZcB-4gbyis");

        Assert.NotNull(result);
        Assert.Equal("Bhavani", result.Name);
        Assert.Equal(11.4470564, result.Latitude, 4);
        Assert.Equal(77.6839768, result.Longitude, 4);
        Assert.Equal("Erode", result.District);
        Assert.Equal("Tamil Nadu", result.State);
    }

    [Fact]
    public async Task GetPlaceDetailsAsync_WhenLocationMissing_ReportsInvalidResponse()
    {
        var jsonResponse = """
        {
            "id": "missing_loc",
            "formattedAddress": "Unknown Place"
        }
        """;

        var (service, _) = CreateService(HttpStatusCode.OK, jsonResponse);

        var error = await Assert.ThrowsAsync<GeocodingException>(() => service.GetPlaceDetailsAsync("missing_loc"));
        Assert.Equal(GeocodingFailure.InvalidResponse, error.Failure);
    }

    [Fact]
    public async Task GeocodeAddressAsync_WhenRawCoordinates_ParsesDirectlyWithoutApi()
    {
        var (service, handler) = CreateService(HttpStatusCode.OK, "{}");

        var result = await service.GeocodeAddressAsync("11.0012, 77.0874");

        Assert.NotNull(result);
        Assert.Equal(11.0012, result.Latitude, 4);
        Assert.Equal(77.0874, result.Longitude, 4);
        Assert.Equal(0, handler.CallCount); // zero network requests made for raw coords!
    }

    [Fact]
    public async Task GeocodeAddressAsync_WhenTextSearchReturnsPlace_ReturnsDetails()
    {
        var jsonResponse = """
        {
            "places": [
                {
                    "id": "places/ChIJtest123",
                    "formattedAddress": "Vinayaga Nagar, Kurumbapalayam, Coimbatore, Tamil Nadu 641107",
                    "displayName": { "text": "Vinayaga Nagar" },
                    "location": {
                        "latitude": 11.0789,
                        "longitude": 77.0123
                    },
                    "addressComponents": [
                        { "longText": "Kurumbapalayam", "types": ["locality"] },
                        { "longText": "Coimbatore", "types": ["administrative_area_level_2"] },
                        { "longText": "Tamil Nadu", "types": ["administrative_area_level_1"] },
                        { "longText": "India", "types": ["country"] }
                    ]
                }
            ]
        }
        """;

        var (service, _) = CreateService(HttpStatusCode.OK, jsonResponse);

        var result = await service.GeocodeAddressAsync("Vinayaga nagar, Kurumbapalayam");

        Assert.NotNull(result);
        Assert.Equal("Vinayaga Nagar", result.Name);
        Assert.Equal(11.0789, result.Latitude, 4);
        Assert.Equal(77.0123, result.Longitude, 4);
        Assert.Equal("Kurumbapalayam", result.Locality);
        Assert.Equal("Coimbatore", result.District);
    }
    [Fact]
    public async Task MissingConfiguration_IsNotAnEmptySearchResult()
    {
        var (service, handler) = CreateService(HttpStatusCode.OK, "{}", apiKey: "");
        var error = await Assert.ThrowsAsync<GeocodingException>(() => service.SearchLocalitiesAsync("Bhavani"));
        Assert.Equal(GeocodingFailure.NotConfigured, error.Failure);
        Assert.Equal(0, handler.CallCount);
    }

    [Theory]
    [InlineData(429, GeocodingFailure.RateLimited)]
    [InlineData(500, GeocodingFailure.Unavailable)]
    public async Task ProviderFailures_AreNotCachedOrReturnedAsNoMatches(int status, GeocodingFailure expected)
    {
        var (service, handler) = CreateService((HttpStatusCode)status, "private-provider-response");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var error = await Assert.ThrowsAsync<GeocodingException>(() => service.SearchLocalitiesAsync("Bhavani"));
            Assert.Equal(expected, error.Failure);
            Assert.DoesNotContain("private-provider-response", error.Message);
        }
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task GenuineEmptySearch_IsSuccessful()
    {
        var (service, handler) = CreateService(HttpStatusCode.OK, "{}");
        Assert.Empty(await service.SearchLocalitiesAsync("no-matching-place"));
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task MalformedProviderResponse_IsNotAnEmptySearchResult()
    {
        var (service, _) = CreateService(HttpStatusCode.OK, "<html>error</html>");
        var error = await Assert.ThrowsAsync<GeocodingException>(() => service.SearchLocalitiesAsync("Bhavani"));
        Assert.Equal(GeocodingFailure.InvalidResponse, error.Failure);
    }

    [Fact]
    public async Task MissingAdministrativeFields_AreNotInventedAsCoimbatore()
    {
        var (service, _) = CreateService(HttpStatusCode.OK, """{"id":"test-place","displayName":{"text":"Bhavani"},"location":{"latitude":11.4471,"longitude":77.684}}""");
        var place = await service.GetPlaceDetailsAsync("test-place");
        Assert.Equal("", place!.District);
        Assert.Equal("", place.State);
        Assert.Equal("", place.Country);
    }

    [Fact]
    public async Task GenuineMissingPlace_IsNull()
    {
        var (service, _) = CreateService(HttpStatusCode.NotFound, "{}");
        Assert.Null(await service.GetPlaceDetailsAsync("removed-place"));
    }

    [Fact]
    public async Task CallerCancellation_IsPropagated_AndProviderTimeoutIsExplicit()
    {
        var (service, handler) = CreateService(HttpStatusCode.OK, "{}");
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SearchLocalitiesAsync("Bhavani", cancel.Token));
        Assert.Equal(0, handler.CallCount);
        var (slow, _) = CreateService(HttpStatusCode.OK, "{}", responseFactory: _ => throw new TaskCanceledException());
        var error = await Assert.ThrowsAsync<GeocodingException>(() => slow.SearchLocalitiesAsync("Bhavani"));
        Assert.Equal(GeocodingFailure.Timeout, error.Failure);
    }

    [Fact]
    public async Task ReverseGeocodeCoordinatesAsync_ParsesNeighborhoodLocalityAndDistrict()
    {
        var json = """
        {
          "status": "OK",
          "results": [
            {
              "formatted_address": "Kuruppanaickenpalayam, Bhavani, Tamil Nadu 638301, India",
              "address_components": [
                { "long_name": "Kuruppanaickenpalayam", "types": ["neighborhood", "sublocality"] },
                { "long_name": "Bhavani", "types": ["locality"] },
                { "long_name": "Bhavani", "types": ["administrative_area_level_3"] },
                { "long_name": "Erode", "types": ["administrative_area_level_2"] },
                { "long_name": "Tamil Nadu", "types": ["administrative_area_level_1"] },
                { "long_name": "Cauvery River Bridge", "types": ["establishment"] }
              ]
            }
          ]
        }
        """;

        var (service, handler) = CreateService(HttpStatusCode.OK, json);
        var result = await service.ReverseGeocodeCoordinatesAsync(11.4500, 77.6800);

        Assert.NotNull(result);
        Assert.Equal("Kuruppanaickenpalayam", result.Neighborhood);
        Assert.Equal("Bhavani", result.Locality);
        Assert.Equal("Erode", result.District);
        Assert.Equal("Tamil Nadu", result.State);
        Assert.Contains("Cauvery River Bridge", result.NearbyLandmarks);
        Assert.Contains("Kuruppanaickenpalayam", result.SpecificLocationQuery);
    }
}

