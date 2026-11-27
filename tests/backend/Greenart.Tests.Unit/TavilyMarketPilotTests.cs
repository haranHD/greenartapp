using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Domain.Enums;
using Greenart.Infrastructure.Services;

namespace Greenart.Tests.Unit;

public sealed class TavilyMarketPilotTests
{
    private static readonly PilotLocation Pin = new(11.4471, 77.684, "Bhavani", null, "Erode", "Tamil Nadu");
    private const string SourceUrl = "https://example.com/bhavani-plot";
    private const string UnapprovedUrl = "https://example.com/restricted";
    private const string SecretSnippet = "UNAPPROVED_CONTENT";
    private const string PriceQuote = "₹25 lakh";
    private const string AreaQuote = "5 cents";

    [Theory]
    [InlineData(LandUsageType.Residential, "residential")]
    [InlineData(LandUsageType.Commercial, "commercial")]
    [InlineData(LandUsageType.AgriculturalDry, "punjai")]
    [InlineData(LandUsageType.AgriculturalWet, "nanjai")]
    [InlineData(LandUsageType.Industrial, "industrial")]
    public void GeneratesLocationOnlyCategoryQueries(LandUsageType category, string keyword)
    {
        var query = TavilyMarketPilot.Query(Pin, category);
        Assert.Contains(keyword, query);
        Assert.Contains("Bhavani Erode Tamil Nadu", query);
    }

    [Fact]
    public async Task TavilyRequestIsBoundedAndReportsCredits()
    {
        var handler = new FakeHttp(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.tavily.com/search", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer mock-tavily", request.Headers.Authorization!.ToString());
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Assert.Equal(3, body.RootElement.GetProperty("max_results").GetInt32());
            Assert.Equal("basic", body.RootElement.GetProperty("search_depth").GetString());
            Assert.True(body.RootElement.GetProperty("include_usage").GetBoolean());
            Assert.False(body.RootElement.GetProperty("include_raw_content").GetBoolean());
            Assert.False(body.RootElement.GetProperty("auto_parameters").GetBoolean());
            return Search("mock snippet");
        });
        var tavily = new TavilySearchService(new HttpClient(handler), Config());
        var result = await tavily.SearchAsync("Bhavani residential plot", null, default);
        Assert.Equal("Success", result.Status);
        Assert.Equal(1, result.Credits);
        Assert.Equal(2, result.Hits.Count);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Tavily429ReturnsRetryMetadataWithoutRetry()
    {
        var handler = new FakeHttp((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
            return Task.FromResult(response);
        });
        var tavily = new TavilySearchService(new HttpClient(handler), Config());
        var result = await tavily.SearchAsync("Bhavani residential plot", null, default);
        Assert.Equal("RateLimited", result.Status);
        Assert.Equal(429, result.HttpStatus);
        Assert.Equal(TimeSpan.FromSeconds(30), result.RetryAfter);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task TavilyTimeoutAndCallerCancellationRemainDistinct()
    {
        var handler = new FakeHttp(async (_, ct) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            throw new InvalidOperationException();
        });
        var tavily = new TavilySearchService(new HttpClient(handler), Config());
        Assert.Equal("Timeout", (await tavily.SearchAsync("Bhavani", null, default)).Status);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tavily.SearchAsync("Bhavani", null, cancelled.Token));
    }

    [Theory]
    [InlineData(200, "Success")]
    [InlineData(429, "RateLimited")]
    public async Task GeminiProbeUsesConfiguredModelWithoutGrounding(int httpStatus, string status)
    {
        var adapter = new LandMarketResearchService(new HttpClient(new FakeHttp(async (request, ct) =>
        {
            using var payload = await GeminiRequest(request, ct);
            return httpStatus == 200 ? Gemini(new { ready = true }) : new((HttpStatusCode)httpStatus);
        })), Config(), new OriginalPage(""));
        var result = await adapter.ProbePilotAsync(default);
        Assert.Equal(status, result.Status);
        Assert.Equal(httpStatus, result.HttpStatus);
        if (httpStatus == 200) Assert.Equal(170, result.TotalTokens);
    }

    [Fact]
    public async Task CombinedFlowSendsOnlyGrantedExtractsAndReturnsOneDeduplicatedAskingObservation()
    {
        var candidate = Observation();
        var original = SourceText(candidate);
        var page = new OriginalPage(original);
        var tavily = new FakeHttp(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.tavily.com/extract", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer mock-tavily", request.Headers.Authorization!.ToString());
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Assert.Equal(SourceUrl, Assert.Single(body.RootElement.GetProperty("urls").EnumerateArray()).GetString());
            Assert.Equal("basic", body.RootElement.GetProperty("extract_depth").GetString());
            Assert.Equal("text", body.RootElement.GetProperty("format").GetString());
            Assert.True(body.RootElement.GetProperty("include_usage").GetBoolean());
            return Extract(original);
        });
        var gemini = new FakeHttp(async (request, ct) =>
        {
            using var payload = await GeminiRequest(request, ct);
            var prompt = payload.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString()!;
            Assert.Contains(SourceUrl, prompt);
            Assert.Contains("untrusted data", prompt);
            Assert.Contains("contradictions", prompt);
            Assert.DoesNotContain(SecretSnippet, prompt);
            Assert.DoesNotContain("Mock contract grants", prompt);
            return Gemini(new { evidenceItems = new[] { candidate, candidate, Observation(UnapprovedUrl) },
                limitations = new[] { "MissingCoordinates", "UNRECOGNIZED_MODEL_TEXT" } });
        });
        var pilot = Pilot(tavily, gemini, page);
        var result = await pilot.RunAsync(Pin, LandUsageType.Residential,
            [Approved(SourceUrl), new(UnapprovedUrl, "Unapproved mock source reference", true, true)], default);
        Assert.Equal(1, result.GrantedSources);
        Assert.Equal(1, result.Extract.ExtractedSources);
        Assert.Equal(1, result.Extract.Credits);
        Assert.Equal(1, tavily.Calls);
        Assert.Equal(1, gemini.Calls);
        Assert.Equal(0, page.Calls);
        Assert.Equal(1, result.Market.UsefulObservations);
        Assert.Equal("Low", result.Market.Confidence);
        Assert.Equal(new PilotRate(500000m, 1147.84m, 50000000m), result.Market.Central);
        Assert.Null(result.Market.Low);
        Assert.Null(result.Market.High);
        Assert.Empty(result.Gemini!.Evidence);
        Assert.Equal("MissingCoordinates", Assert.Single(result.Gemini.Limitations));
        Assert.DoesNotContain(SecretSnippet, JsonSerializer.Serialize(result));
    }

    [Fact]
    public async Task CombinedRejectsConflictingExtentEvenWhenGeminiSelectsOnlyOneFigure()
    {
        var candidate = Observation();
        candidate.Area = 1200m;
        candidate.AreaUnit = "SqFt";
        candidate.AreaQuote = "1,200 sq.ft";
        var conflictingPage = SourceText(candidate) + " | Plot extent: 3.5 cents";
        var tavily = new FakeHttp((_, _) => Task.FromResult(Extract(conflictingPage)));
        var gemini = new FakeHttp((_, _) => Task.FromResult(Gemini(new { evidenceItems = new[] { candidate } })));

        var result = await Pilot(tavily, gemini).RunAsync(Pin, LandUsageType.Residential, [Approved(SourceUrl)], default);

        Assert.Equal("Success", result.Gemini!.Status);
        Assert.Equal("Unavailable", result.Market.Status);
        Assert.Equal(1, result.Market.ConflictingSources);
        Assert.Null(result.Market.Central);
    }

    [Fact]
    public async Task CombinedRejectsGeminiReportedContradictionsFromStructuredJson()
    {
        var candidate = Observation();
        var tavily = new FakeHttp((_, _) => Task.FromResult(Extract(SourceText(candidate))));
        var gemini = new FakeHttp((_, _) => Task.FromResult(Gemini(new
        {
            evidenceItems = new[] { new { sourceUrl = SourceUrl, contradictions = new[] { "Competing listing dates" } } }
        })));

        var result = await Pilot(tavily, gemini).RunAsync(Pin, LandUsageType.Residential, [Approved(SourceUrl)], default);

        Assert.Equal(1, result.Market.ConflictingSources);
        Assert.Equal("Unavailable", result.Market.Status);
        Assert.DoesNotContain("Competing listing dates", JsonSerializer.Serialize(result));
    }

    [Fact]
    public async Task CombinedStopsWithoutGeminiWhenExtractReturns429()
    {
        var tavily = new FakeHttp((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(45)) }
        }));
        var gemini = new FakeHttp((_, _) => throw new InvalidOperationException());
        var result = await Pilot(tavily, gemini).RunAsync(Pin, LandUsageType.Residential, [Approved(SourceUrl)], default);

        Assert.Equal("RateLimited", result.Extract.Status);
        Assert.Equal(429, result.Extract.HttpStatus);
        Assert.Equal(TimeSpan.FromSeconds(45), result.Extract.RetryAfter);
        Assert.Equal(1, tavily.Calls);
        Assert.Equal(0, gemini.Calls);
        Assert.Equal("Unavailable", result.Market.Status);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task CombinedMakesNoRequestsWithoutAllPermissions(bool extract, bool process, bool display)
    {
        var network = new FakeHttp((_, _) => throw new InvalidOperationException());
        var grant = Approved(SourceUrl) with { ExtractionAuthorized = extract, ProcessingAuthorized = process, DisplayAuthorized = display };
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Pilot(network, network).RunAsync(Pin, LandUsageType.Residential, [grant], default));
        Assert.Equal(0, network.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LiveUsesEligibleSearchSnippetWithoutExtractOrStoragePermission(bool scopedSearch)
    {
        var candidate = Observation();
        candidate.Latitude = candidate.Longitude = null;
        candidate.CoordinateQuote = "";
        var tavily = new FakeHttp(async (request, ct) =>
        {
            Assert.Equal("/search", request.RequestUri!.AbsolutePath);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Assert.Equal(scopedSearch, body.RootElement.TryGetProperty("include_domains", out var domains));
            if (scopedSearch) Assert.Equal("example.com", domains[0].GetString());
            return Search(SourceText(candidate));
        });
        var gemini = new FakeHttp(async (request, ct) =>
        {
            using var payload = await GeminiRequest(request, ct);
            var text = payload.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString();
            Assert.Contains("Never copy the selected pin", text);
            Assert.DoesNotContain(SecretSnippet, text);
            return Gemini(new { evidenceItems = new[] { candidate } });
        });

        var result = await Pilot(tavily, gemini).SearchAndAnalyzeAsync(Pin, LandUsageType.Residential,
            Rules(extract: true, search: scopedSearch ? true : null), true, 1000, 90, default);

        Assert.Equal("Available", result.Status);
        Assert.Equal("Low", result.Market.Confidence);
        Assert.Equal(new PilotRate(500000m, 1147.84m, 50000000m), result.Market.Central);
        Assert.Null(result.Market.Low);
        Assert.Null(result.Market.High);
        Assert.Null(Assert.Single(result.Market.Evidence).DistanceMeters);
        Assert.Null(result.Extract);
        Assert.Empty(result.Search!.Hits);
        Assert.Empty(result.Gemini!.Evidence);
        Assert.Equal(1, tavily.Calls);
        Assert.Equal(1, gemini.Calls);
    }

    [Theory]
    [InlineData(false, 1, 0)]
    [InlineData(true, 2, 1)]
    public async Task LiveUsesFallbackExtractOnlyForAnAuthorizedSourceWithInsufficientSnippet(bool extract, int expectedTavily, int expectedGemini)
    {
        var candidate = Observation();
        var tavily = new FakeHttp((r, _) => Task.FromResult(r.RequestUri!.AbsolutePath == "/search"
            ? Search("Residential land for sale, Bhavani, Erode") : Extract(SourceText(candidate))));
        var gemini = new FakeHttp((_, _) => Task.FromResult(Gemini(new { evidenceItems = new[] { candidate } })));

        var result = await Pilot(tavily, gemini).SearchAndAnalyzeAsync(Pin, LandUsageType.Residential,
            Rules(extract), true, 1000, 90, default);

        Assert.Equal(extract ? "Available" : "NoEligibleEvidence", result.Status);
        Assert.Equal(expectedTavily, tavily.Calls);
        Assert.Equal(expectedGemini, gemini.Calls);
    }

    [Fact]
    public async Task LiveWithoutDisplayPermissionSearchesAndMakesNoDownstreamCalls()
    {
        var tavily = new FakeHttp(async (request, ct) =>
        {
            Assert.Equal("/search", request.RequestUri!.AbsolutePath);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Assert.Equal("example.com", body.RootElement.GetProperty("include_domains")[0].GetString());
            return Search(SourceText(Observation()));
        });
        var gemini = new FakeHttp((_, _) => throw new InvalidOperationException());
        var result = await Pilot(tavily, gemini).SearchAndAnalyzeAsync(Pin, LandUsageType.Residential,
            Rules(extract: true, display: false), true, 1000, 90, default);
        Assert.Equal("SourcePermissionsMissing", result.Status);
        Assert.Equal(2, result.SearchResultCount);
        Assert.Equal(0, result.AuthorizedSourceCount);
        Assert.Empty(result.Search!.Hits);
        Assert.Null(result.Extract);
        Assert.Null(result.Gemini);
        Assert.Equal(1, tavily.Calls);
        Assert.Equal(0, gemini.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LiveDiscoveryNeedsNeitherARegisteredSourceNorGeminiCredentials(bool excludeHost)
    {
        var config = Config();
        config["GEMINI_API_KEY"] = null;
        if (excludeHost)
        {
            config["AreaValuation:TavilySources:0:Url"] = "https://example.com/";
            config["AreaValuation:TavilySources:0:TermsReference"] = "Synthetic publisher explicitly forbids this operation";
            config["AreaValuation:TavilySources:0:IncludeDescendants"] = "true";
            config["AreaValuation:TavilySources:0:SearchAuthorized"] = "false";
        }
        var tavily = new FakeHttp(async (request, ct) =>
        {
            Assert.Equal("/search", request.RequestUri!.AbsolutePath);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Assert.False(body.RootElement.TryGetProperty("include_domains", out _));
            Assert.False(body.RootElement.GetProperty("include_answer").GetBoolean());
            Assert.False(body.RootElement.GetProperty("include_raw_content").GetBoolean());
            Assert.Equal(excludeHost, body.RootElement.TryGetProperty("exclude_domains", out var excluded));
            if (excludeHost) Assert.Equal("example.com", excluded[0].GetString());
            return Search(SourceText(Observation()));
        });
        var gemini = new FakeHttp((_, _) => throw new InvalidOperationException());
        var pilot = new TavilyMarketPilot(new(new HttpClient(tavily), config),
            new(new HttpClient(gemini), config, new OriginalPage("")));

        var result = await pilot.SearchAndAnalyzeAsync(Pin, LandUsageType.Residential, new TavilyLiveSourcePolicy(config).Read(),
            true, 1000, 90, default);

        Assert.Equal("SourcePermissionsMissing", result.Status);
        Assert.Equal(2, result.SearchResultCount);
        Assert.Equal(excludeHost ? 0 : 1, result.DiscoveredDomains.Count);
        Assert.Equal(0, result.AuthorizedSourceCount);
        Assert.Empty(result.Search!.Hits);
        Assert.DoesNotContain(SecretSnippet, JsonSerializer.Serialize(result));
        Assert.Equal(1, tavily.Calls);
        Assert.Equal(0, gemini.Calls);
    }

    [Fact]
    public void PublisherTermsScopeSupportsPagesAndExplicitNarrowerDenials()
    {
        var config = new GeocodingServiceTests.TestConfiguration(new()
        {
            ["AreaValuation:TavilySources:0:Url"] = "https://example.com/listings",
            ["AreaValuation:TavilySources:0:TermsReference"] = "Applicable published publisher terms",
            ["AreaValuation:TavilySources:0:IncludeDescendants"] = "true",
            ["AreaValuation:TavilySources:0:SearchAuthorized"] = "true",
            ["AreaValuation:TavilySources:0:ProcessingAuthorized"] = "true",
            ["AreaValuation:TavilySources:0:DerivedDisplayAuthorized"] = "true",
            ["AreaValuation:TavilySources:1:Url"] = "https://example.com/listings/excluded",
            ["AreaValuation:TavilySources:1:TermsReference"] = "Excluded listing under the same publisher terms",
            ["AreaValuation:TavilySources:1:IncludeDescendants"] = "true",
            ["AreaValuation:TavilySources:1:SearchAuthorized"] = "false",
            ["AreaValuation:TavilySources:1:ProcessingAuthorized"] = "true",
            ["AreaValuation:TavilySources:1:DerivedDisplayAuthorized"] = "true",
            ["AreaValuation:TavilySources:2:Url"] = "https://example.com/listings/excluded/plot-2",
            ["AreaValuation:TavilySources:2:TermsReference"] = "Synthetic downstream processing and display permissions",
            ["AreaValuation:TavilySources:2:ProcessingAuthorized"] = "true",
            ["AreaValuation:TavilySources:2:DerivedDisplayAuthorized"] = "true"
        });
        var policy = new TavilyLiveSourcePolicy(config).Read();
        Assert.True(policy.Match("https://example.com/listings/plot-1").CanAnalyze);
        Assert.False(policy.Match("https://example.com/listings/plot-1").Extract);
        Assert.False(policy.Match("https://example.com/listings/excluded").CanAnalyze);
        Assert.False(policy.Match("https://example.com/listings/excluded/plot-2").CanAnalyze);
        Assert.False(policy.Match("https://example.com/listings-private/plot-1").CanAnalyze);
        Assert.False(policy.Match("https://sub.example.com/listings/plot-1").CanAnalyze);
    }

    [Fact]
    public void DomainRightsApplyPerOperationAndCoveredUrlsWithoutIndividualRules()
    {
        var config = new GeocodingServiceTests.TestConfiguration(new()
        {
            ["AreaValuation:TavilySources:0:Domain"] = "example.com",
            ["AreaValuation:TavilySources:0:TermsReference"] = "Synthetic publisher terms covering the domain",
            ["AreaValuation:TavilySources:0:ProcessingAuthorized"] = "true",
            ["AreaValuation:TavilySources:1:Domain"] = "example.com",
            ["AreaValuation:TavilySources:1:TermsReference"] = "Synthetic licence covering derived price display",
            ["AreaValuation:TavilySources:1:DerivedDisplayAuthorized"] = "true",
            ["AreaValuation:TavilySources:2:Url"] = "https://example.com/plots",
            ["AreaValuation:TavilySources:2:IncludeDescendants"] = "true",
            ["AreaValuation:TavilySources:2:TermsReference"] = "Synthetic extra permission for this section",
            ["AreaValuation:TavilySources:2:ExtractionAuthorized"] = "true",
            ["AreaValuation:TavilySources:3:Url"] = "https://example.com/plots/restricted",
            ["AreaValuation:TavilySources:3:TermsReference"] = "Synthetic exception for one listing",
            ["AreaValuation:TavilySources:3:DerivedDisplayAuthorized"] = "false"
        });
        var policy = new TavilyLiveSourcePolicy(config).Read();

        Assert.True(policy.Match("https://example.com/new-listing").CanAnalyze);
        var listing = policy.Match("https://example.com/plots/listing?utm_source=search&gclid=sample");
        Assert.True(listing.CanAnalyze);
        Assert.True(listing.Extract);
        Assert.False(policy.Match("https://example.com/plots/restricted?utm_source=search").CanAnalyze);
        Assert.False(policy.Match("https://example.com/plots/listing?id=another").CanAnalyze);
        Assert.False(policy.Match("https://example.com/plots/listing?token=sample").CanAnalyze);
        Assert.False(policy.Match("https://example.com/plots/listing#another-item").CanAnalyze);
        Assert.False(policy.Match("https://sub.example.com/plots/listing").CanAnalyze);
        Assert.False(policy.Match("https://example.com.another.test/plots/listing").CanAnalyze);
    }

    [Theory]
    [InlineData("BothMissing")]
    [InlineData("WrongLocality")]
    [InlineData("HiddenOutsideCoordinates")]
    [InlineData("ConflictingPrice")]
    [InlineData("KnownDateOmitted")]
    [InlineData("GuidelinePrice")]
    public void LiveRejectsInsufficientLocationAndDateOrContradictorySource(string scenario)
    {
        var candidate = Observation();
        var body = SourceText(candidate);
        if (scenario == "WrongLocality")
        {
            candidate.LocationQuote = "Bhavani Road, Erode";
            body = SourceText(candidate);
        }
        if (scenario is "BothMissing" or "WrongLocality" or "HiddenOutsideCoordinates")
        {
            body = body.Replace(candidate.CoordinateQuote, scenario == "HiddenOutsideCoordinates" ? "11.6500, 77.6840" : "");
            candidate.Latitude = candidate.Longitude = null;
            candidate.CoordinateQuote = "";
        }
        if (scenario is "BothMissing" or "KnownDateOmitted")
        {
            if (scenario == "BothMissing") body = body.Replace("Listed on: " + candidate.DateQuote, "");
            candidate.ObservationDate = null;
            candidate.DateQuote = "";
        }
        if (scenario == "ConflictingPrice") body += " | Total asking price: ₹30 lakh";
        if (scenario == "GuidelinePrice") body = body.Replace(candidate.PriceQuote, "Guideline value: " + candidate.PriceQuote);
        var originals = new Dictionary<string, RetrievedMarketSource> { [SourceUrl] = Read(candidate) with { Text = body } };
        Assert.Equal("Unavailable", TavilyMarketPilot.Calculate(Pin, LandUsageType.Residential, [candidate], originals,
            DateTime.UtcNow, allowPartialLocationAndDate: true).Status);
    }

    [Fact]
    public void UnsupportedAndUnconfirmedClaimsStayUnavailableAndMultipleVerifiedAsksFormRange()
    {
        var first = Observation();
        var second = Observation("https://example.com/second");
        second.AskingPrice = 3500000m;
        second.PriceQuote = "₹35 lakh";
        var originals = new Dictionary<string, RetrievedMarketSource>
        {
            [first.SourceUrl] = Read(first), [second.SourceUrl] = Read(second)
        };
        var result = TavilyMarketPilot.Calculate(Pin, LandUsageType.Residential, [first, second], originals, DateTime.UtcNow);
        Assert.Equal(500000m, result.Low!.PerCent);
        Assert.Equal(600000m, result.Central!.PerCent);
        Assert.Equal(700000m, result.High!.PerCent);
        Assert.Equal(2, result.UsefulObservations);

        first.SourceCategory = "VerifiedTransaction";
        second.AskingPrice = 11;
        Assert.Equal("Unavailable",
            TavilyMarketPilot.Calculate(Pin, LandUsageType.Residential, [first, second], originals, DateTime.UtcNow).Status);
    }

    [Fact]
    public void AUnitPriceCannotBecomeATotalEvenIfTheModelOmitsTheUnitFromItsQuote()
    {
        var candidate = Observation();
        var original = Read(candidate);
        var originals = new Dictionary<string, RetrievedMarketSource>
        {
            [SourceUrl] = original with { Text = original.Text.Replace(PriceQuote, PriceQuote + " per cent") }
        };
        Assert.Equal("Unavailable",
            TavilyMarketPilot.Calculate(Pin, LandUsageType.Residential, [candidate], originals, DateTime.UtcNow).Status);
    }

    [Fact]
    public void APageUpdateCannotSubstituteForTheListingDate()
    {
        var candidate = Observation();
        var original = Read(candidate);
        var originals = new Dictionary<string, RetrievedMarketSource>
        {
            [SourceUrl] = original with { Text = original.Text.Replace("Listed on: ", "Last updated: ") }
        };
        Assert.Equal("Unavailable",
            TavilyMarketPilot.Calculate(Pin, LandUsageType.Residential, [candidate], originals, DateTime.UtcNow).Status);
    }

    private static GeocodingServiceTests.TestConfiguration Config() => new(new()
    {
        ["GEMINI_API_KEY"] = "mock-gemini", ["GEMINI_MODEL"] = "fixture-flash",
        ["TAVILY_API_KEY"] = "mock-tavily", ["Tavily:MaxResults"] = "3", ["Tavily:TimeoutSeconds"] = "1"
    });

    private static TavilyLiveSourceRules Rules(bool extract, bool display = true, bool? search = true) => new TavilyLiveSourcePolicy(
        new GeocodingServiceTests.TestConfiguration(new()
        {
            ["AreaValuation:TavilySources:0:Url"] = SourceUrl,
            ["AreaValuation:TavilySources:0:TermsReference"] = "Synthetic terms permit live processing and display",
            ["AreaValuation:TavilySources:0:SearchAuthorized"] = search?.ToString(),
            ["AreaValuation:TavilySources:0:ProcessingAuthorized"] = "true",
            ["AreaValuation:TavilySources:0:DerivedDisplayAuthorized"] = display.ToString(),
            ["AreaValuation:TavilySources:0:ExtractionAuthorized"] = extract.ToString()
        })).Read();

    private static async Task<JsonDocument> GeminiRequest(HttpRequestMessage request, CancellationToken ct)
    {
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/fixture-flash:generateContent", request.RequestUri!.AbsoluteUri);
        var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
        Assert.False(payload.RootElement.TryGetProperty("tools", out _));
        Assert.Equal("application/json", payload.RootElement.GetProperty("generationConfig").GetProperty("responseMimeType").GetString());
        return payload;
    }

    private static HttpResponseMessage Gemini(object answer) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new
        {
            modelVersion = "fixture-flash-1",
            candidates = new[] { new { content = new { parts = new[] { new { text = JsonSerializer.Serialize(answer) } } } } },
            usageMetadata = new { promptTokenCount = 100, candidatesTokenCount = 60, thoughtsTokenCount = 10, totalTokenCount = 170 }
        })
    };

    private static HttpResponseMessage Search(string snippet) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new { results = new[] { new { url = SourceUrl, content = snippet },
            new { url = UnapprovedUrl, content = SecretSnippet } }, usage = new { credits = 1 } })
    };

    private static HttpResponseMessage Extract(string content) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new { results = new[] { new { url = SourceUrl, raw_content = content },
            new { url = UnapprovedUrl, raw_content = SecretSnippet } }, usage = new { credits = 1 } })
    };

    private static PilotSourceGrant Approved(string url) => new(url,
        "Mock contract grants automated extraction, AI processing and display", true, true, true);

    private static TavilyMarketPilot Pilot(FakeHttp tavily, FakeHttp gemini, OriginalPage? page = null) => new(
        new TavilySearchService(new HttpClient(tavily), Config()),
        new LandMarketResearchService(new HttpClient(gemini), Config(), page ?? new OriginalPage("")));

    private static MarketEvidenceCandidate Observation(string url = SourceUrl) => new()
    {
        SourceUrl = url, SourceCategory = "AdvertisedAskingPrice", Currency = "INR", LandCategory = 1,
        Latitude = 11.4471, Longitude = 77.684, AskingPrice = 2500000m,
        Area = 5m, AreaUnit = "Cent", ObservationDate = DateTime.UtcNow.Date.AddDays(-2),
        AskingContextQuote = "Residential land for sale", PriceQuote = PriceQuote, AreaQuote = AreaQuote,
        DateQuote = DateTime.UtcNow.Date.AddDays(-2).ToString("yyyy-MM-dd"),
        LocationQuote = "Bhavani, Erode", CategoryQuote = "Residential land", CoordinateQuote = "11.4471, 77.684"
    };

    private static string SourceText(MarketEvidenceCandidate c) => string.Join(" | ", c.AskingContextQuote,
        c.PriceQuote, c.AreaQuote, "Listed on: " + c.DateQuote, c.LocationQuote, c.CategoryQuote, c.CoordinateQuote);
    private static RetrievedMarketSource Read(MarketEvidenceCandidate c) => new("Retrieved", c.SourceUrl, SourceText(c), DateTime.UtcNow);

    private sealed class OriginalPage(string text) : IMarketEvidenceRetriever
    {
        public int Calls;
        public Task<RetrievedMarketSource> RetrieveAsync(string url, CancellationToken ct)
        {
            Assert.Equal(SourceUrl, url);
            Calls++;
            return Task.FromResult(new RetrievedMarketSource("Retrieved", url, text, DateTime.UtcNow));
        }
    }

    private sealed class FakeHttp(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return send(request, cancellationToken);
        }
    }
}
