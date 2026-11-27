#if DEBUG
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Domain.Enums;
using Greenart.Infrastructure.Services;

namespace Greenart.Api.Pricing;

internal static class AreaValuationDevelopmentFixtures
{
    private const int Port = 5057;
    private const int RadiusMeters = 1000;
    private const string ListingUrl = "https://valuation-fixtures.test/bhavani/plot";
    private const string Quote = "Residential land for sale";
    private const string PriceQuote = "₹12.5 lakh";
    private const string AreaQuote = "5 cents";
    private const string LocationQuote = "Bhavani, Erode";
    private static readonly PilotLocation Pin = new(11.4471, 77.6840, "Bhavani", "Bhavani", "Erode", "Tamil Nadu");

    internal static bool Enabled(IWebHostEnvironment environment, IConfiguration configuration) =>
        environment.IsDevelopment() && configuration.GetValue<bool>("AreaValuation:DevelopmentFixtures");

    internal static WebApplication Build(WebApplicationBuilder builder)
    {
        if (!Enabled(builder.Environment, builder.Configuration))
            throw new InvalidOperationException("Valuation fixtures require an opt-in Development host.");

        builder.WebHost.ConfigureKestrel(options => options.ListenLocalhost(Port));
        builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
            .SetIsOriginAllowed(origin => Uri.TryCreate(origin, UriKind.Absolute, out var url) && url.IsLoopback)
            .AllowAnyHeader().WithMethods("POST")));
        var app = builder.Build();
        app.UseCors();
        app.MapPost(AreaValuationEndpoints.Path, (AreaValuationRequest input, HttpContext http, CancellationToken ct) =>
            AreaValuationEndpoints.Respond(input, http, Calculate, ct));
        return app;
    }

    private static async Task<AreaValuationResult> Calculate(double latitude, double longitude, CancellationToken ct)
    {
        var isBhavani = latitude == Pin.Latitude && longitude == Pin.Longitude;
        AreaValuationResult Response(AreaCategoryResult? residential, string reason) =>
            new(new(latitude, longitude), isBhavani ? Pin.Locality : null, isBhavani ? Pin.Taluk : null,
                isBhavani ? Pin.District : null, Pin.State, AreaValuationService.Categories.Select(category =>
                    category == LandUsageType.Residential && residential != null ? residential :
                        new AreaCategoryResult(category.ToString(), "Unavailable", Limitation: reason, Origin: "Fixture")).ToArray(),
                IsSynthetic: true);
        if (!isBhavani) return Response(null, "Development fixtures are available for the Bhavani test pin.");

        var now = DateTime.UtcNow;
        var listed = now.Date.AddDays(-1);
        var dateQuote = listed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var snippet = $"Synthetic listing | {Quote} | {LocationQuote} | Total asking price: {PriceQuote} | {AreaQuote} | Listed on: {dateQuote}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TAVILY_API_KEY"] = "synthetic-fixture",
            ["GEMINI_API_KEY"] = "synthetic-fixture",
            ["GEMINI_MODEL"] = "fixture-extraction",
            ["AreaValuation:TavilySources:0:Domain"] = "valuation-fixtures.test",
            ["AreaValuation:TavilySources:0:TermsReference"] = "GreenArt synthetic fixture",
            ["AreaValuation:TavilySources:0:ProcessingAuthorized"] = "true",
            ["AreaValuation:TavilySources:0:DerivedDisplayAuthorized"] = "true"
        }).Build();

        using var tavily = new HttpClient(new FixtureTransport("https://api.tavily.com/search", _ =>
            new { results = new[] { new { url = ListingUrl, content = snippet } } }));
        using var gemini = new HttpClient(new FixtureTransport(
            "https://generativelanguage.googleapis.com/v1beta/models/fixture-extraction:generateContent", payload =>
            {
                var prompt = payload.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString();
                if (payload.TryGetProperty("tools", out _) || prompt?.Contains(ListingUrl, StringComparison.Ordinal) != true)
                    throw new InvalidOperationException("Unexpected Gemini fixture prompt.");

                var answer = JsonSerializer.Serialize(new { evidenceItems = new[] { new MarketEvidenceCandidate
                {
                    SourceUrl = ListingUrl, SourceCategory = "AdvertisedAskingPrice", Currency = "INR",
                    LandCategory = (int)LandUsageType.Residential, Area = 5m, AreaUnit = "Cent", AskingPrice = 1250000m,
                    ObservationDate = listed, DateQuote = dateQuote, LocationQuote = LocationQuote,
                    AskingContextQuote = Quote, CategoryQuote = "Residential land", PriceQuote = PriceQuote, AreaQuote = AreaQuote
                } } });
                return new { modelVersion = "fixture-extraction",
                    candidates = new[] { new { content = new { parts = new[] { new { text = answer } } } } } };
            }));

        var pilot = new TavilyMarketPilot(new(tavily, config), new(gemini, config, new FixtureRetriever()));
        var result = await pilot.SearchAndAnalyzeAsync(Pin, LandUsageType.Residential, new TavilyLiveSourcePolicy(config).Read(),
            allowExtract: false, RadiusMeters, maxAgeDays: 90, ct);
        var row = result.Market.Central == null ? null : AreaValuationService.FormatTavilyMarket(
            LandUsageType.Residential, result.Market, now, RadiusMeters, synthetic: true);
        return Response(row, "The development fixture covers residential land only.");
    }

    private sealed class FixtureTransport(string endpoint, Func<JsonElement, object> reply) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method != HttpMethod.Post || request.RequestUri?.AbsoluteUri != endpoint || request.Content == null)
                throw new InvalidOperationException("The development fixture has no access to external providers.");

            using var payload = JsonDocument.Parse(await request.Content.ReadAsStringAsync(ct));
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(reply(payload.RootElement)) };
        }
    }

    private sealed class FixtureRetriever : IMarketEvidenceRetriever
    {
        public Task<RetrievedMarketSource> RetrieveAsync(string url, CancellationToken ct) =>
            throw new InvalidOperationException("The development fixture cannot retrieve external evidence.");
    }
}
#endif
