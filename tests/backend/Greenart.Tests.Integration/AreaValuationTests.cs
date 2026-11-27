using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Greenart.Api.Pricing;
using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Domain.Entities;
using Greenart.Domain.Enums;
using Greenart.Infrastructure.Persistence;
using Greenart.Infrastructure.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit.Abstractions;

namespace Greenart.Tests.Integration;

public class AreaValuationTests(ITestOutputHelper output)
{
    private const string Pin = "/api/v1/estimates/area-market";
    private const double Lat = 11.4471;
    private const double Lon = 77.684;

#if DEBUG
    [Fact]
    public async Task DevelopmentFixtureUsesTheSameValuationRouteAndHasNoDatabaseServices()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("AreaValuation:DevelopmentFixtures", "true");
        });
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(Pin, new { latitude = Lat, longitude = Lon });
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        var result = (await response.Content.ReadFromJsonAsync<AreaValuationResult>())!;
        Assert.True(result.IsSynthetic);
        var residential = Assert.Single(result.Categories.Where(row => row.Central != null));
        Assert.Equal("Residential", residential.Category);
        Assert.Equal("Fixture", residential.Origin);
        Assert.Equal("Low", residential.Reliability);
        Assert.Equal(new AreaRate(250000m, 573.92m, 25000000m), residential.Central);
        Assert.Null(residential.Low);
        Assert.Null(residential.High);
        Assert.All(result.Categories, row => Assert.Equal("Fixture", row.Origin));
        using var scope = factory.Services.CreateScope();
        Assert.Null(scope.ServiceProvider.GetService<LandPriceDbContext>());

        using var anotherPin = await client.PostAsJsonAsync(Pin, new { latitude = 10.45, longitude = 77.5161 });
        anotherPin.EnsureSuccessStatusCode();
        var unavailable = (await anotherPin.Content.ReadFromJsonAsync<AreaValuationResult>())!;
        Assert.True(unavailable.IsSynthetic);
        Assert.All(unavailable.Categories, row => Assert.Null(row.Central));
    }
#endif

    [Fact]
    public async Task ProductionFixtureSettingDoesNotExposeSyntheticEndpoint()
    {
        using var factory = Factory().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("AreaValuation:DevelopmentFixtures", "true");
        });
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync(Pin, new { latitude = Lat, longitude = Lon });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task LocationOnlyContractHandlesUnresolvedCoordinatesAndRejectsInvalidOrAnonymousRequests()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        var pin = new { latitude = 10.4500, longitude = 77.5161 };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Pin, pin)).StatusCode);
        await AuthenticateCustomer(factory, client);

        using var response = await client.PostAsJsonAsync(Pin, pin);
        response.EnsureSuccessStatusCode();
        var raw = await response.Content.ReadAsStringAsync();
        output.WriteLine("Palani HTTP {0} {1}", (int)response.StatusCode, raw);
        var body = JsonSerializer.Deserialize<AreaValuationResult>(raw, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(body);
        Assert.Equal(new CoordinatesDto(pin.latitude, pin.longitude), body.SelectedLocation);
        Assert.All(body.Categories, c => Assert.Equal("Live research is disabled.", c.Limitation));
        Assert.Null(body.Taluk);
        Assert.Null(body.Locality);
        Assert.Equal(5, body.Categories.Length);
        Assert.All(body.Categories, c =>
        {
            Assert.Equal("Unavailable", c.Status);
            Assert.Null(c.Central);
        });

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Pin, new { longitude = Lon })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Pin, new { latitude = Lon, longitude = Lat })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/area-market/usage")).StatusCode);
        for (var attempt = 0; attempt < 60; attempt++)
        {
            using var limited = await client.PostAsJsonAsync(Pin, pin);
            if (limited.StatusCode == HttpStatusCode.TooManyRequests) return;
        }
        Assert.Fail("The valuation limiter did not activate.");
    }

    [Theory]
    [InlineData(true, "PublisherAgreement")]
    [InlineData(false, "OpenData")]
    [InlineData(true, "Unknown")]
    [InlineData(true, "OpenData")]
    [InlineData(true, "DeniedOpenData")]
    public async Task TavilyPilotReturnsTheExistingContractWithoutWritingResearch(bool sufficient, string sourceTerms)
    {
        var openData = sourceTerms is "OpenData" or "DeniedOpenData";
        var listingUrl = openData ? "https://www.data.gov.in/resource/bhavani-residential-report" :
            "https://www.example.com/bhavani/residential-plot";
        var permitted = sourceTerms is "OpenData" or "PublisherAgreement";
        const string snippet = "Residential land asking prices in Bhavani, Erode range from ₹4 lakh to ₹6 lakh per cent.";
        const string openDataTerms = "\nGovernment Open Data License – India\nData Provider: Test Department\nPublished on: 2026-11-21";
        var hitContent = (sufficient ? snippet : "Residential land in Bhavani, Erode") + (openData ? openDataTerms : "");
        const string excludedSnippet = "EXCLUDED_TAVILY_SNIPPET";
        var tavilyCalls = 0;
        var geminiCalls = 0;
        using var factory = Factory().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("AreaValuation:TavilyPilotEnabled", "true");
            builder.UseSetting("AreaValuation:AuthorizedLiveResearch", "true");
            builder.UseSetting("AreaValuation:AuthorizedPersistence", "false");
            builder.UseSetting("AreaValuation:RefreshEnabled", "false");
            if (sourceTerms == "PublisherAgreement")
            {
                builder.UseSetting("AreaValuation:TavilySources:0:Domain", "example.com");
                builder.UseSetting("AreaValuation:TavilySources:0:IncludeSubdomains", "true");
                builder.UseSetting("AreaValuation:TavilySources:0:TermsReference", "Test publisher allows ephemeral use and derived display across the domain");
                builder.UseSetting("AreaValuation:TavilySources:0:SearchAuthorized", "true");
                builder.UseSetting("AreaValuation:TavilySources:0:ProcessingAuthorized", "true");
                builder.UseSetting("AreaValuation:TavilySources:0:DerivedDisplayAuthorized", "true");
                builder.UseSetting("AreaValuation:TavilySources:1:Url", "https://www.example.com/restricted");
                builder.UseSetting("AreaValuation:TavilySources:1:TermsReference", "Test exception excludes this page from analysis");
                builder.UseSetting("AreaValuation:TavilySources:1:ProcessingAuthorized", "false");
            }
            if (sourceTerms == "DeniedOpenData")
            {
                builder.UseSetting("AreaValuation:TavilySources:0:Url", listingUrl);
                builder.UseSetting("AreaValuation:TavilySources:0:TermsReference", "Test exception excludes this resource");
                builder.UseSetting("AreaValuation:TavilySources:0:DerivedDisplayAuthorized", "false");
            }
            builder.UseSetting("TAVILY_API_KEY", "fixture-tavily");
            builder.UseSetting("PriceResearch:Gemini:ApiKey", "fixture-gemini");
            builder.UseSetting("PriceResearch:Gemini:Model", "gemini-3-flash-preview");
            builder.UseSetting("PRICE_RESEARCH_ENABLED", "true");
            builder.UseSetting("MARKET_RESEARCH_SOURCE_MODE", "AuthorizedEvidence");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IGeocodingService>();
                services.AddSingleton<IGeocodingService>(new TestGeocoder("Erode"));
                services.AddHttpClient(nameof(TavilySearchService)).ConfigurePrimaryHttpMessageHandler(() =>
                    new FixtureHandler(async (request, ct) =>
                    {
                        Interlocked.Increment(ref tavilyCalls);
                        Assert.Equal("/search", request.RequestUri!.AbsolutePath);
                        using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
                        Assert.Contains("bhavani erode Tamil Nadu", payload.RootElement.GetProperty("query").GetString());
                        Assert.False(payload.RootElement.TryGetProperty("include_domains", out _));
                        return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new
                        {
                            results = new[]
                            {
                                new { url = listingUrl + "?utm_source=tavily", content = hitContent, title = "Test market report" },
                                new { url = "https://www.example.com/restricted", content = snippet + excludedSnippet, title = "Excluded source" }
                            },
                            usage = new { credits = 1 }
                        }) };
                    }));
                services.AddHttpClient(nameof(LandMarketResearchService)).ConfigurePrimaryHttpMessageHandler(() =>
                    new FixtureHandler(async (request, ct) =>
                    {
                        Interlocked.Increment(ref geminiCalls);
                        Assert.Contains("/gemini-3-flash-preview:generateContent", request.RequestUri!.AbsolutePath);
                        using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
                        Assert.False(payload.RootElement.TryGetProperty("tools", out _));
                        var prompt = payload.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString();
                        Assert.Contains(listingUrl, prompt);
                        Assert.DoesNotContain(excludedSnippet, prompt);
                        Assert.DoesNotContain("utm_source", prompt);
                        Assert.NotNull(prompt);
                        using var input = JsonDocument.Parse(prompt[(prompt.IndexOf("DATA_JSON:", StringComparison.Ordinal) + "DATA_JSON:".Length)..]);
                        var json = JsonSerializer.Serialize(new { ranges = new[] { new
                        {
                            landCategory = 1, status = "Available", locality = "Bhavani", district = "Erode", currency = "INR",
                            minimumPerCent = 400000m, maximumPerCent = 600000m, confidence = "Low", basis = "PublishedAskingRange",
                            estimationBasis = "Published local asking range.", researchDate = input.RootElement.GetProperty("researchDate").GetString(),
                            lowerEvidence = new { sourceUrl = listingUrl, quote = snippet, amountQuote = "₹4 lakh", amount = 400000m, unit = "Cent" },
                            upperEvidence = new { sourceUrl = listingUrl, quote = snippet, amountQuote = "₹6 lakh", amount = 600000m, unit = "Cent" }
                        } } });
                        return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new
                        {
                            modelVersion = "gemini-3-flash-preview",
                            candidates = new[] { new { content = new { parts = new[] { new { text = json } } } } }
                        }) };
                    }));
            });
        });
        using var client = factory.CreateClient();
        await AuthenticateCustomer(factory, client);

        using var response = await client.PostAsJsonAsync(Pin, new { latitude = Lat, longitude = Lon });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var raw = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<AreaValuationResult>(raw, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.DoesNotContain(excludedSnippet, raw);
        Assert.DoesNotContain("Residential land asking prices", raw);
        Assert.Equal(new CoordinatesDto(Lat, Lon), result.SelectedLocation);
        Assert.Equal(5, result.Categories.Length);
        var residential = Assert.Single(result.Categories.Where(c => c.Category == "Residential"));
        var available = sufficient && permitted;
        Assert.Equal(available ? "Available" : "Unavailable", residential.Status);
        Assert.All(result.Categories.Where(c => c.Category != "Residential"), c => Assert.Equal("Unavailable", c.Status));
        if (available)
        {
            Assert.Equal(new AreaRate(500000m, 1147.84m, 50000000m), residential.Central);
            Assert.Equal("Low", residential.Reliability);
            Assert.Equal("AdvertisedAskingPrice", residential.SourceCategory);
            Assert.Equal("Live", residential.Origin);
            Assert.NotNull(residential.ResearchedUtc);
            Assert.Contains(listingUrl, raw);
            if (openData) Assert.Contains("Gazette-Notification_OpenDataLicense_13.02.2017.pdf", raw);
            Assert.Equal(400000m, residential.Low?.PerCent);
            Assert.Equal(600000m, residential.High?.PerCent);
        }
        else
        {
            Assert.Null(residential.Central);
            Assert.Equal(permitted ? "There is insufficient validated asking-price evidence." :
                "Search found no usable sources with terms permitting temporary AI processing and aggregate price display.", residential.Limitation);
            Assert.Null(residential.Low);
            Assert.Null(residential.High);
        }
        Assert.Null(residential.ExpiresUtc);
        Assert.Equal(1, tavilyCalls);
        Assert.Equal(available ? 1 : 0, geminiCalls);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LandPriceDbContext>();
        Assert.Empty(await db.AreaMarketLocations.ToListAsync());
        Assert.Empty(await db.AreaMarketResearch.ToListAsync());
        Assert.Empty(await db.PriceResearch.ToListAsync());
        Assert.Empty(await db.MarketResearchEvidence.ToListAsync());
        Assert.Equal(0, await db.LandPriceRecords.CountAsync());
    }

    [Theory]
    [InlineData("InventedUrl")]
    [InlineData("WrongCategory")]
    [InlineData("WrongSourceCategory")]
    [InlineData("OutsideCoverage")]
    [InlineData("DuplicatedObservation")]
    public void UnsupportedEvidenceProducesNoPrice(string scenario)
    {
        var location = new AreaMarketLocation { Latitude = Lat, Longitude = Lon, Taluk = "Bhavani" };
        var job = AreaValuationService.NewJob(location, LandUsageType.Residential, DateTime.UtcNow, 1000);
        var sources = SourceList(Guid.NewGuid());
        var outcome = MockOutcome(job.Category, sources, Lat, Lon);
        var suspect = outcome.Research.Evidence[1];
        switch (scenario)
        {
            case "InventedUrl": suspect.ResolvedUrl = "https://invented.example/plot"; break;
            case "WrongCategory": suspect.Observation.LandCategory = (int)LandUsageType.Commercial; break;
            case "WrongSourceCategory": suspect.Observation.SourceCategory = "VerifiedTransaction"; break;
            case "OutsideCoverage": suspect.Observation.Latitude = Lat + 0.03; break;
            case "DuplicatedObservation": suspect.Observation = outcome.Research.Evidence[0].Observation; break;
        }
        Assert.Empty(AreaValuationEvidence.Extract(job, outcome, sources, DateTime.UtcNow, 90));
    }

    [PostGisFact]
    public async Task PostGisQueueDeduplicatesAndPreservesExpiredHistoryAcrossFailedAndSuccessfulRefresh()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("GREENART_AREA_TEST_DB")!);
        Assert.StartsWith("/tmp/greenart-area.", connection.Host);
        Assert.Equal("greenart_area_test", connection.Database);
        LandPriceDbContext Context() => new(new DbContextOptionsBuilder<LandPriceDbContext>()
            .UseNpgsql(connection.ConnectionString, o => o.UseNetTopologySuite()).Options);

        var options = new AreaValuationOptions(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["AreaValuation:AuthorizedPersistence"] = "true",
                ["AreaValuation:RefreshEnabled"] = "true", ["AreaValuation:DailyResearchCalls"] = "20",
                ["AreaValuation:MonthlyResearchCalls"] = "40" }).Build());
        var provider = new MockResearch();
        using var db = Context();
        var admin = new User(Guid.NewGuid(), $"{Guid.NewGuid():N}@example.test", "Test Admin",
            Guid.NewGuid().ToString(), role: UserRole.Administrator);
        var registration = new PriceResearch("Bhavani", "Erode", Lat, Lon, LandUsageType.Residential, 1000, "Unknown", "");
        registration.ConfigureGroundedRequest(admin.Id, "Bhavani", null, "", null);
        registration.SetAuthorizedSources(JsonSerializer.Serialize(SourceList(admin.Id)));
        db.AddRange(admin, registration);
        await db.SaveChangesAsync();

        registration.SetAuthorizedSources(JsonSerializer.Serialize(SourceList(admin.Id).Select(s => s with
        {
            RetrievalAndStorageAuthorized = false, LiveProcessingAuthorized = true
        })));
        await db.SaveChangesAsync();

        var liveProvider = new MockResearch();
        using (var liveFactory = Factory().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("AreaValuation:AuthorizedLiveResearch", "true");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<LandPriceDbContext>();
                services.AddScoped(_ => Context());
                services.RemoveAll<IGeocodingService>();
                services.AddSingleton<IGeocodingService>(new TestGeocoder("Erode"));
                services.RemoveAll<ILandMarketResearchService>();
                services.AddSingleton<ILandMarketResearchService>(liveProvider);
            });
        }))
        using (var client = liveFactory.CreateClient())
        {
            await AuthenticateCustomer(liveFactory, client);
            for (var n = 0; n < 2; n++)
            {
                using var response = await client.PostAsJsonAsync(Pin, new { latitude = Lat, longitude = Lon });
                response.EnsureSuccessStatusCode();
                Assert.True(response.Headers.CacheControl?.NoStore);
                var live = (await response.Content.ReadFromJsonAsync<AreaValuationResult>())!;
                Assert.Equal("Live", live.Categories[0].Origin);
                Assert.Equal(200000m, live.Categories[0].Central!.PerCent);
                Assert.Null(live.Categories[0].ExpiresUtc);
                Assert.All(live.Categories.Skip(1), row => Assert.Equal("Unavailable", row.Status));
                output.WriteLine("Bhavani request-only {0}", JsonSerializer.Serialize(live, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            }
        }
        Assert.Equal(2, liveProvider.Calls);
        Assert.True(liveProvider.LastInput?.RequestOnly);
        Assert.Empty(await db.AreaMarketLocations.ToListAsync());
        Assert.Empty(await db.AreaMarketResearch.ToListAsync());
        registration.SetAuthorizedSources(JsonSerializer.Serialize(SourceList(admin.Id)));
        await db.SaveChangesAsync();

        async Task<AreaValuationResult> Query(double latitude = Lat, string district = "Erode")
        {
            await using var requestDb = Context();
            var service = new AreaValuationService(requestDb, new TestGeocoder(district), options, provider);
            return await service.Get(latitude, Lon, default);
        }
        await Task.WhenAll(Query(), Query());
        Assert.Single(await db.AreaMarketLocations.ToListAsync());
        Assert.Equal(5, await db.AreaMarketResearch.CountAsync());
        Assert.Equal(0, provider.Calls);

        await db.AreaMarketResearch.Where(j => j.Category != LandUsageType.Residential)
            .ExecuteUpdateAsync(x => x.SetProperty(j => j.DueUtc, DateTime.UtcNow.AddDays(1)));
        using var dependencies = new ServiceCollection().BuildServiceProvider();
        var worker = new AreaValuationWorker(dependencies.GetRequiredService<IServiceScopeFactory>(),
            options, NullLogger<AreaValuationWorker>.Instance);
        async Task Work()
        {
            await using var workerDb = Context();
            await worker.ProcessOne(workerDb, provider, default);
        }
        await Task.WhenAll(Work(), Work());
        Assert.Equal(1, provider.Calls);
        var result = await Query();
        var residential = result.Categories.Single(c => c.Category == "Residential");
        Assert.Equal("Available", residential.Status);
        Assert.Equal("Cache", residential.Origin);
        Assert.Equal(200_000m, residential.Central!.PerCent);
        Assert.Equal(459.14m, residential.Central.PerSqFt);
        Assert.Equal(20_000_000m, residential.Central.PerAcre);
        Assert.Equal("AdvertisedAskingPrice", residential.SourceCategory);
        output.WriteLine("Bhavani mock cache {0}", JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.All(result.Categories.Where(c => c.Category != "Residential"), c => Assert.Null(c.Central));
        Assert.Equal("Available", (await Query(Lat + 0.0005)).Categories[0].Status);
        Assert.Null((await Query(Lat + 0.018)).Categories[0].Central);
        Assert.Null((await Query(district: "Tiruppur")).Categories[0].Central);
        Assert.Equal(1, provider.Calls);

        await db.AreaMarketResearch.Where(j => j.Status == "Queued")
            .ExecuteUpdateAsync(x => x.SetProperty(j => j.DueUtc, DateTime.UtcNow.AddDays(1)));
        await db.AreaMarketResearch.Where(j => j.Status == "Available")
            .ExecuteUpdateAsync(x => x.SetProperty(j => j.ExpiresUtc, DateTime.UtcNow.AddSeconds(-1))
                .SetProperty(j => j.DueUtc, DateTime.UtcNow.AddSeconds(-1)));
        var anchorId = (await db.AreaMarketResearch.AsNoTracking().SingleAsync(j => j.Status == "Available")).LocationId;
        await db.AreaMarketResearch.Where(j => j.LocationId == anchorId && j.Category == LandUsageType.Commercial)
            .ExecuteUpdateAsync(x => x.SetProperty(j => j.Status, "Running")
                .SetProperty(j => j.StartedUtc, DateTime.UtcNow.AddMinutes(-6))
                .SetProperty(j => j.LeaseExpiresUtc, DateTime.UtcNow.AddSeconds(-1))
                .SetProperty(j => j.ReservedCalls, 2));
        provider.Timeout = true;
        await Work();
        Assert.True(await db.AreaMarketResearch.AnyAsync(j => j.Failure == "Interrupted"));
        Assert.Null((await Query()).Categories[0].Central);
        var failed = await db.AreaMarketResearch.AsNoTracking().SingleAsync(j => j.Failure == "Timeout");
        Assert.True(failed.DueUtc > DateTime.UtcNow);
        Assert.Equal(1, await db.AreaMarketResearch.CountAsync(j => j.Status == "Available"));

        await db.AreaMarketResearch.Where(j => j.Id == failed.Id)
            .ExecuteUpdateAsync(x => x.SetProperty(j => j.DueUtc, DateTime.UtcNow.AddSeconds(-1)));
        provider.Timeout = false;
        await Work();
        Assert.Equal(3, provider.Calls);
        Assert.Equal("Available", (await Query()).Categories[0].Status);
        Assert.Equal(2, await db.AreaMarketResearch.CountAsync(j => j.Status == "Available"));
        Assert.Equal(0, await db.LandPriceRecords.CountAsync());

        AreaValuationControl.Write(db, false, admin.Id);
        await db.SaveChangesAsync();
        await db.AreaMarketResearch.Where(j => j.Status == "Available")
            .ExecuteUpdateAsync(x => x.SetProperty(j => j.DueUtc, DateTime.UtcNow.AddSeconds(-1)));
        await Work();
        Assert.Equal(3, provider.Calls);
    }

    private static AuthorizedMarketSourceInput[] SourceList(Guid admin) => [
        new("Plot one", "https://example.com/area-one", "Test approval for authorized source use", true, true, RegisteredBy: admin.ToString()),
        new("Plot two", "https://example.com/area-two", "Test approval for authorized source use", true, true, RegisteredBy: admin.ToString())
    ];

    private static GroundedResearchOutcome MockOutcome(LandUsageType category, AuthorizedMarketSourceInput[] sources,
        double lat, double lon)
    {
        var evidence = sources.Select((s, i) => new MarketEvidenceAssessment
        {
            Id = $"e{i}", Status = "EligibleAskingObservation", RetrievalStatus = "Retrieved", ResolvedUrl = s.Url,
            Observation = new MarketEvidenceCandidate
            {
                SourceName = s.Name, SourceUrl = s.Url, SourceCategory = "AdvertisedAskingPrice", Currency = "INR",
                LandCategory = (int)category, Area = 1, AreaUnit = "Cent", AskingPrice = 100_000 + i * 200_000,
                Latitude = lat + i * .0001, Longitude = lon, ObservationDate = DateTime.UtcNow.AddDays(-1),
                LocationQuote = "Bhavani, Bhavani taluk, Erode"
            }
        }).ToList();
        return new(new() { Status = "PassedEvidenceReview", GroundingStatus = "AuthorizedSourcesRetrieved",
                AttemptedCalls = 1, Evidence = evidence },
            new() { Status = "PassedEvidenceReview", AttemptedCalls = 1, AcceptedEvidenceIds = evidence.Select(e => e.Id).ToArray() });
    }

    private sealed class MockResearch : ILandMarketResearchService
    {
        public bool IsConfigured => true;
        public int Calls;
        public bool Timeout;
        public LandResearchInput? LastInput;
        public Task<GroundedResearchOutcome> AnalyzeAsync(LandResearchInput input, CancellationToken ct)
        {
            LastInput = input;
            Interlocked.Increment(ref Calls);
            if (Timeout) throw new OperationCanceledException();
            return Task.FromResult(MockOutcome(input.LandUsage, input.AuthorizedSources!, input.Latitude, input.Longitude));
        }
    }

    private sealed class FixtureHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class TestGeocoder(string? district = null) : IGeocodingService
    {
        public Task<IReadOnlyList<LocalitySuggestionDto>> SearchLocalitiesAsync(string query, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<LocalityDetailsDto?> GetPlaceDetailsAsync(string placeId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<LocalityDetailsDto?> GeocodeAddressAsync(string address, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ReverseGeocodeResultDto?> ReverseGeocodeCoordinatesAsync(double latitude, double longitude, CancellationToken ct = default) =>
            Task.FromResult<ReverseGeocodeResultDto?>(district == null ? null : new("", "Bhavani", "", "Bhavani", district, "Tamil Nadu", [], ""));
    }

    private sealed class PostGisFactAttribute : FactAttribute
    {
        public PostGisFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("GREENART_AREA_TEST_DB") == null)
                Skip = "Requires the disposable migrated area valuation PostGIS database.";
        }
    }

    private static async Task AuthenticateCustomer(WebApplicationFactory<Program> factory, HttpClient client)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LandPriceDbContext>();
        var user = new User(Guid.NewGuid(), "area-test@example.test", "Customer", Guid.NewGuid().ToString());
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static WebApplicationFactory<Program> Factory()
    {
        var database = Guid.NewGuid().ToString();
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Database:InitializeOnStartup", "false");
            builder.UseSetting("AreaValuation:AuthorizedPersistence", "false");
            builder.UseSetting("JWT_SECRET_KEY", "Area-valuation-test-signing-key-at-least-32");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<LandPriceDbContext>();
                services.AddScoped(_ => new LandPriceDbContext(new DbContextOptionsBuilder<LandPriceDbContext>()
                    .UseInMemoryDatabase(database).Options));
                services.RemoveAll<IGeocodingService>();
                services.AddSingleton<IGeocodingService>(new TestGeocoder());
            });
        });
    }
}
