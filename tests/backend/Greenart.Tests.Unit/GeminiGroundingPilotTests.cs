using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Greenart.Infrastructure.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace Greenart.Tests.Unit;

public sealed class GeminiGroundingPilotTests
{
    private const string Model = "gemini-3-flash-preview";
    private const double Latitude = 11.4471;
    private const double Longitude = 77.684;

    private const string Instructions = """
        Act as a professional real estate market research expert specializing in Tamil Nadu, India.
        Research current land market prices for the supplied point using live Google Search.
        Report separate sections for agricultural dry land, agricultural wet land, residential land, commercial land and industrial land.
        For each category give the low, central indicative and high INR price per cent supported by evidence,
        supporting listings and source links, original observation or listing dates, geographic relevance,
        confidence and the estimation basis. Explain any missing range. Research nearby villages where
        relevant and name the actual location of each observation. Investigate available evidence about
        road connectivity, infrastructure, development, agricultural potential and commercial potential.
        Use only the supplied point and administrative location as inputs. Keep advertised asking prices
        separate from confirmed transactions. Identify independently supported sale evidence explicitly.
        Government guideline values are not market prices. A low-confidence indication is acceptable only
        if limited credible evidence supports it. Do not invent values, sources, dates, transactions or
        negotiation discounts. Report unavailable where credible evidence is absent. Keep the answer
        readable in five clearly labelled sections and preserve source attribution.
        """;

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task BhavaniPilotVerifiesGroundingDisplayFieldsThroughMockTransport(
        bool queryMetadata, bool suggestions)
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        using var maps = new HttpClient(new MockTransport((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("maps.googleapis.com", request.RequestUri!.Host);
            Assert.Contains("latlng=11.4471,77.684", request.RequestUri.Query);
            return Task.FromResult<object>(new
            {
                status = "OK",
                results = new[] { new { address_components = new[] {
                    Component("Bhavani", "locality"), Component("Bhavani", "administrative_area_level_3"),
                    Component("Erode", "administrative_area_level_2"), Component("Tamil Nadu", "administrative_area_level_1")
                } } }
            });
        }));
        var config = new GeocodingServiceTests.TestConfiguration(new Dictionary<string, string?>
        {
            ["GeocodingSettings:ApiKey"] = "mock-only"
        });
        var geocoder = new GooglePlacesGeocodingService(maps, cache, config,
            NullLogger<GooglePlacesGeocodingService>.Instance);
        var place = (await geocoder.ResolveAdministrativeLocationAsync(Latitude, Longitude))!;
        var location = new { latitude = Latitude, longitude = Longitude,
            locality = place.Locality, taluk = place.Taluk, district = place.District, state = place.State };
        var prompt = Instructions + "\nLocation: " + JsonSerializer.Serialize(location);

        using var gemini = new HttpClient(new MockTransport(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal($"https://generativelanguage.googleapis.com/v1beta/models/{Model}:generateContent",
                request.RequestUri!.AbsoluteUri);
            Assert.Equal("mock-only", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Assert.Equal(JsonValueKind.Object, body.RootElement.GetProperty("tools")[0].GetProperty("googleSearch").ValueKind);
            var text = body.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString();
            Assert.Equal(prompt, text);
            Assert.Contains("\"locality\":\"Bhavani\",\"taluk\":\"Bhavani\",\"district\":\"Erode\",\"state\":\"Tamil Nadu\"", text);
            return new
            {
                candidates = new[] { new {
                    content = new { parts = new[] { new { text = "Synthetic display envelope, with no price observations." } } },
                    groundingMetadata = new {
                        webSearchQueries = queryMetadata ? new[] { "synthetic query" } : Array.Empty<string>(),
                        groundingChunks = new[] { new { web = new { uri = "https://example.invalid/mock", title = "Fixture" } } },
                        searchEntryPoint = new { renderedContent = suggestions ? "<span>Mock suggestion</span>" : "" }
                    }
                } },
                usageMetadata = new { promptTokenCount = 100, candidatesTokenCount = 300, totalTokenCount = 400 }
            };
        }));

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/models/{Model}:generateContent");
        request.Headers.Add("x-goog-api-key", "mock-only");
        request.Content = JsonContent.Create(new
        {
            contents = new[] { new { parts = new[] { new { text = prompt } } } },
            tools = new[] { new { googleSearch = new { } } },
            generationConfig = new { maxOutputTokens = 4096 }
        });
        using var response = await gemini.SendAsync(request);
        response.EnsureSuccessStatusCode();
        using var responseBody = await response.Content.ReadFromJsonAsync<JsonDocument>();
        var metadata = responseBody!.RootElement.GetProperty("candidates")[0].GetProperty("groundingMetadata");
        Assert.Equal(queryMetadata, metadata.GetProperty("webSearchQueries").GetArrayLength() > 0);
        Assert.Equal(suggestions, !string.IsNullOrWhiteSpace(metadata.GetProperty("searchEntryPoint").GetProperty("renderedContent").GetString()));
        Assert.Single(metadata.GetProperty("groundingChunks").EnumerateArray());
        Assert.Equal(400, responseBody.RootElement.GetProperty("usageMetadata").GetProperty("totalTokenCount").GetInt32());
    }

    private static object Component(string name, string type) => new { long_name = name, types = new[] { type } };

    private sealed class MockTransport(Func<HttpRequestMessage, CancellationToken, Task<object>> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(await respond(request, cancellationToken)) };
    }
}
