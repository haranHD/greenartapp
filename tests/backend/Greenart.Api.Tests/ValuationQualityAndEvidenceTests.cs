using System.Net.Http;
using System.Text.Json;
using Greenart.Api.Configuration;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Models;
using Greenart.Api.Services.AI;
using Greenart.Api.Services.Location;
using Greenart.Api.Services.Valuation;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Greenart.Api.Tests;

public sealed class ValuationQualityAndEvidenceTests
{
    [Fact]
    public void SharedPricePreservesRatesAndReturnsOnlyTheCurrentCallersPin()
    {
        var first = new AreaMarketEstimateResponse
        {
            SelectedLocation = new() { Latitude = 11.341, Longitude = 77.7172, Location = new() { Locality = "First hint" } },
            Categories = [new() { Category = "Residential", Status = "Available", Central = new() { PerCent = 80000m } }]
        };
        var next = new AreaMarketEstimateRequest
        {
            Latitude = 11.34103, Longitude = 77.7172, Location = new() { Locality = "Second hint" }
        };
        var bytes = ValuationService.WriteMemoryResult(first);
        Assert.DoesNotContain("First hint", System.Text.Encoding.UTF8.GetString(bytes));
        var hit = ValuationService.ReadMemoryResult(bytes, next);
        Assert.Equal(11.341, first.SelectedLocation.Latitude);
        Assert.Equal(next.Latitude, hit.SelectedLocation.Latitude);
        Assert.Equal("Second hint", hit.SelectedLocation.Location!.Locality);
        Assert.Equal(80000m, Assert.Single(hit.Categories).Central!.PerCent);
    }

    [Fact]
    public void PromptService_SanitizesInvalidFragmentsAndBuildsLocationQueries()
    {
        var template = """
            Locality={{LOCALITY}}
            Town={{TOWN_OR_MUNICIPALITY}}
            Taluk={{TALUK}}
            District={{DISTRICT}}
            Alt={{ALTERNATIVE_SPELLINGS}}
            Nearby={{NEARBY_LOCALITIES}}
            Queries:
            {{SEARCH_QUERIES}}
            Area:
            {{AREA_CONTEXT}}
            """;
        var service = new ValuationPromptService(template);
        var location = new ResolvedLocation
        {
            Latitude = 11.3410,
            Longitude = 77.7172,
            Locality = "Kannampalayam",
            TownOrMunicipality = "Sulur",
            Taluk = "Sulur",
            District = "Coimbatore",
            State = "Tamil Nadu",
            NearbyLocalities = ["[no name]", "Sulur", "Neelambur"]
        };
        var area = new AreaContextInfo
        {
            IsAvailable = true,
            PromptSummary = "- Within 1 km: [no name], Kannampalayam School"
        };

        var prompt = service.BuildPrompt(location, area, "2026-12-03");

        Assert.DoesNotContain("[no name]", prompt);
        Assert.Contains("Kannampalayam", prompt);
        Assert.Contains("Sulur", prompt);
        Assert.Contains("Coimbatore", prompt);
        Assert.Contains("Kannampallayam", prompt);
        Assert.Contains("Residential plots for sale in Kannampalayam Coimbatore price per cent", prompt);
    }

    [Fact]
    public void ClaudeBuildRequestPayload_IncludesLocalizationAndConfigurableEffort()
    {
        var options = new AiOptions
        {
            Provider = "Claude",
            WebSearchEnabled = true,
            MaxWebSearches = 5,
            MaxOutputTokens = 16384,
            Anthropic = new AnthropicProviderOptions
            {
                ApiKey = "sk-ant-test",
                Model = "claude-haiku-5-5",
                ReasoningEffort = "medium"
            }
        };
        var provider = new ClaudeValuationProvider(new HttpClient(), options, NullLogger<ClaudeValuationProvider>.Instance);
        var context = new ValuationContext
        {
            Location = new ResolvedLocation { Locality = "Perundurai", District = "Erode", State = "Tamil Nadu" },
            AreaContext = new AreaContextInfo(),
            MasterPrompt = "Test prompt",
            ResearchDate = "2026-12-03"
        };

        var json = JsonSerializer.Serialize(provider.BuildRequestPayload(context, "claude-haiku-5-5"));
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("claude-haiku-5-5", root.GetProperty("model").GetString());
        Assert.Equal("medium", root.GetProperty("output_config").GetProperty("effort").GetString());
        var tool = root.GetProperty("tools")[0];
        Assert.Equal(5, tool.GetProperty("max_uses").GetInt32());
        Assert.Equal("IN", tool.GetProperty("user_location").GetProperty("country").GetString());
        Assert.Equal("Tamil Nadu", tool.GetProperty("user_location").GetProperty("region").GetString());
        Assert.Equal("Erode", tool.GetProperty("user_location").GetProperty("city").GetString());
    }

    [Fact]
    public void ComparableValidator_RejectsWrongDistrictDuplicatesMissingExtentAndUnverifiedUrls()
    {
        var target = new ResolvedLocation { Locality = "Bhavani", District = "Erode", State = "Tamil Nadu" };
        var citations = new List<AiSourceReference>
        {
            new() { Title = "99acres", Url = "https://www.99acres.com/bhavani-plot-1" },
            new() { Title = "Magicbricks", Url = "https://www.magicbricks.com/bhavani-plot-2" },
            new() { Title = "Housing", Url = "https://housing.com/bhavani-plot-3" }
        };

        var comps = new List<AiNearbyComparison>
        {
            // Valid #1 (10 cents, 40L -> 4L/cent)
            new() { Title = "Plot 1", LandCategory = "Residential", Locality = "Bhavani", District = "Erode", ApproximateDistance = "1.2 km", PropertyExtent = "10 cents", TotalAskingPriceInr = 4_000_000m, SourceUrl = "https://www.99acres.com/bhavani-plot-1", ListingDate = DateTime.UtcNow.AddDays(-15).ToString("yyyy-MM-dd") },
            // Duplicate URL of #1
            new() { Title = "Plot 1 Dup", LandCategory = "Residential", Locality = "Bhavani", District = "Erode", ApproximateDistance = "1.2 km", PropertyExtent = "10 cents", TotalAskingPriceInr = 4_000_000m, SourceUrl = "https://www.99acres.com/bhavani-plot-1", ListingDate = DateTime.UtcNow.AddDays(-15).ToString("yyyy-MM-dd") },
            // Wrong district
            new() { Title = "Wrong Dist", LandCategory = "Residential", Locality = "Bhavani", District = "Salem", ApproximateDistance = "2 km", PropertyExtent = "5 cents", TotalAskingPriceInr = 2_500_000m, SourceUrl = "https://www.magicbricks.com/bhavani-plot-2" },
            // Missing extent
            new() { Title = "No Extent", LandCategory = "Residential", Locality = "Bhavani", District = "Erode", PropertyExtent = null, TotalAskingPriceInr = 3_000_000m, SourceUrl = "https://housing.com/bhavani-plot-3" },
            // Invented URL not in citations
            new() { Title = "Fake URL", LandCategory = "Residential", Locality = "Bhavani", District = "Erode", PropertyExtent = "5 cents", TotalAskingPriceInr = 2_000_000m, SourceUrl = "https://fake-portal.example/invented" },
            // Valid #2 (1 acre = 100 cents? no, residential 4356 sqft = 10 cents, 45L -> 4.5L/cent)
            new() { Title = "Plot 2", LandCategory = "Residential", Locality = "Bhavani", District = "Erode", ApproximateDistance = "2.5 km", PropertyExtent = "4356 sq.ft", TotalAskingPriceInr = 4_500_000m, SourceUrl = "https://www.magicbricks.com/bhavani-plot-2", ListingDate = DateTime.UtcNow.AddDays(-20).ToString("yyyy-MM-dd") },
            // Valid #3 (5 cents, 21L -> 4.2L/cent)
            new() { Title = "Plot 3", LandCategory = "Residential", Locality = "Bhavani", District = "Erode", ApproximateDistance = "3.0 km", PropertyExtent = "5 cents", TotalAskingPriceInr = 2_100_000m, SourceUrl = "https://housing.com/bhavani-plot-3", ListingDate = DateTime.UtcNow.AddDays(-10).ToString("yyyy-MM-dd") },
            // Commercial comparable should not leak into Residential
            new() { Title = "Comm Plot", LandCategory = "Commercial", Locality = "Bhavani", District = "Erode", ApproximateDistance = "1.0 km", PropertyExtent = "5 cents", TotalAskingPriceInr = 9_000_000m, SourceUrl = "https://housing.com/bhavani-plot-3" }
        };

        var summary = ComparableEvidenceValidator.ValidateCategoryComparables(
            LandCategories.Residential,
            comps,
            target,
            AddEvidence(comps, citations),
            DateTime.UtcNow);

        Assert.Equal(3, summary.Validated.Count);
        Assert.Equal(420_000m, summary.ComputedCentralPerCent);
        Assert.Equal(400_000m, summary.ComputedLowPerCent);
        Assert.Equal(450_000m, summary.ComputedHighPerCent);
        Assert.Equal("High", summary.RecommendedConfidence);
        Assert.Equal("LocalitySpecific", summary.LocalityScope);
        Assert.Contains(summary.RejectionReasons, r => r.Contains("could not be linked"));
        Assert.Contains(summary.RejectionReasons, r => r.Contains("duplicate", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(summary.RejectionReasons, r => r.Contains("extent", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(summary.RejectionReasons, r => r.Contains("citations", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ComparableValidator_AcceptsDistinctListingsOnSamePageAndNearbyAcrossDistrictBoundary()
    {
        const string url = "https://example.com/plots";
        var target = new ResolvedLocation { Locality = "Bhavani", District = "Erode", NearbyLocalities = ["Nearby Village"] };
        var citations = new AiSourceReference[] { new() { Url = url } };
        var comps = new AiNearbyComparison[]
        {
            new() { Title = "First parcel", LandCategory = "Residential", Locality = "Bhavani", District = "Erode", PropertyExtent = "5 cents", TotalAskingPriceInr = 2_000_000m, SourceUrl = url },
            new() { Title = "Second parcel", LandCategory = "Residential", Locality = "Bhavani", District = "Erode", PropertyExtent = "5 cents", TotalAskingPriceInr = 2_000_000m, SourceUrl = url },
            new() { Title = "Across the boundary", LandCategory = "Residential", Locality = "Nearby Village", District = "Salem", PropertyExtent = "7 cents", TotalAskingPriceInr = 2_800_000m, SourceUrl = url }
        };

        var listingCitations = AddEvidence(comps, citations);
        for (var index = 0; index < 2; index++)
        {
            comps[index].EvidenceExcerpt = $"Listing ID: HT00{index + 1}. {comps[index].EvidenceExcerpt}";
            listingCitations.Add(new AiSourceReference { Url = url, CitedText = comps[index].EvidenceExcerpt });
        }

        var summary = ComparableEvidenceValidator.ValidateCategoryComparables(
            LandCategories.Residential, comps, target, listingCitations, DateTime.UtcNow);

        Assert.Equal(3, summary.Validated.Count);
        Assert.Empty(summary.RejectionReasons);
        Assert.Equal(400_000m, summary.ComputedCentralPerCent);
    }

    [Fact]
    public void ComparableValidator_ExcludesOutliersAndCapsConfidenceForWiderOrUndatedEvidence()
    {
        var target = new ResolvedLocation { Locality = "Kanjikoil", District = "Erode", State = "Tamil Nadu" };
        var comps = new List<AiNearbyComparison>
        {
            new() { Title = "Broader 1", LandCategory = "AgriculturalDry", Locality = "Perundurai", District = "Erode", ApproximateDistance = "12 km", PropertyExtent = "2 acres", TotalAskingPriceInr = 8_000_000m },
            new() { Title = "Broader 2", LandCategory = "AgriculturalDry", Locality = "Gobichettipalayam", District = "Erode", ApproximateDistance = "18 km", PropertyExtent = "1 acre", TotalAskingPriceInr = 4_200_000m },
            new() { Title = "Broader 3", LandCategory = "AgriculturalDry", Locality = "Perundurai", District = "Erode", ApproximateDistance = "14 km", PropertyExtent = "1.5 acres", TotalAskingPriceInr = 6_000_000m },
            // Extreme outlier: 50L/cent vs ~40k/cent
            new() { Title = "Outlier", LandCategory = "AgriculturalDry", Locality = "Perundurai", District = "Erode", ApproximateDistance = "11 km", PropertyExtent = "1 cent", TotalAskingPriceInr = 5_000_000m }
        };

        var summary = ComparableEvidenceValidator.ValidateCategoryComparables(
            LandCategories.AgriculturalDry,
            comps,
            target,
            AddEvidence(comps),
            DateTime.UtcNow);

        Assert.Equal(3, summary.Validated.Count);
        Assert.Equal("BroaderMarket", summary.LocalityScope);
        Assert.Equal("Low", summary.RecommendedConfidence);
        Assert.Contains(summary.RejectionReasons, r => r.Contains("outlier", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void BuildValidatedResponse_LabelsClaudeRangeWhenEvidenceIsInsufficient()
    {
        var request = new AreaMarketEstimateRequest { Latitude = 11.34, Longitude = 77.71 };
        var location = new ResolvedLocation { Locality = "Erode", District = "Erode", State = "Tamil Nadu" };
        var aiResult = new AiValuationResult
        {
            IsSuccess = true,
            ProviderName = "Claude",
            Citations = [new AiSourceReference { Title = "99acres", Url = "https://www.99acres.com/erode" }],
            Categories =
            [
                new AiCategoryEstimate
                {
                    LandCategory = LandCategories.Residential,
                    Status = "Available",
                    LowPerCent = 400_000m,
                    CentralPerCent = 500_000m,
                    HighPerCent = 600_000m,
                    Confidence = "High", // Overclaimed without comparables
                    Sources = [new AiSourceReference { Title = "99acres", Url = "https://www.99acres.com/erode" }]
                }
            ]
        };

        var response = ValuationService.BuildValidatedResponse(request, location, new AreaContextInfo(), aiResult, "2026-12-03");
        var residential = response.Categories.Single(c => c.Category == LandCategories.Residential);

        Assert.Equal("Available", residential.Status);
        Assert.Equal(400_000m, residential.Low?.PerCent);
        Assert.Equal(500_000m, residential.Central?.PerCent);
        Assert.Equal(600_000m, residential.High?.PerCent);
        Assert.Equal("Low", residential.Reliability);
        Assert.Equal("ClaudeIndicativeEstimate", residential.EvidenceType);
        Assert.Equal("ClaudeIndicativeEstimate", residential.SourceCategory);
        Assert.Empty(residential.Sources!);
        Assert.Equal(0, residential.TotalCandidateCount);
        Assert.Equal(0, residential.RejectedComparablesCount);
        Assert.Equal(0, residential.UsableComparablesCount);
        Assert.Null(residential.LocalityScope);
    }

    [Fact]
    public void ClaudeParser_PreservesDistinctTrustedExcerptsForOnePortalPage()
    {
        const string url = "https://example.com/plots";
        const string first = "Residential land in Sanisanthai, 5 cents, INR 2000000";
        const string second = "Residential land in Sanisanthai, 6 cents, INR 2400000";
        var response = JsonSerializer.Serialize(new
        {
            stop_reason = "end_turn",
            content = new object[]
            {
                new { type = "server_tool_use", name = "web_search", input = new { query = "Sanisanthai residential land" } },
                new { type = "web_search_tool_result", content = new[] { new { url, title = "Listings" } } },
                new
                {
                    type = "text",
                    text = """{"categories":[{"landCategory":"Residential","status":"Unavailable"}]}""",
                    citations = new[] { new { url, cited_text = first }, new { url, cited_text = second } }
                }
            }
        });

        var parsed = ClaudeValuationProvider.ParseApiResponse(response, "claude-haiku-5-5", 1, true);

        Assert.True(parsed.IsSuccess);
        Assert.Equal(["Sanisanthai residential land"], parsed.Diagnostics.WebSearchQueries);
        Assert.Equal(2, parsed.Diagnostics.NativeCitationExcerptCount);
        Assert.Contains(parsed.Citations, citation => citation.Url == url && citation.CitedText == first);
        Assert.Contains(parsed.Citations, citation => citation.Url == url && citation.CitedText == second);
    }

    [Fact]
    public void CompactClaudeEvidence_UsesNativeCitationAndDeterministicMixedExtentRate()
    {
        const string url = "https://example.com/modachur-123";
        const string excerpt = "Listing ID: MD123. Dry agricultural land in Modachur, 1 acre 41 cents, INR 11280000.";
        var research = JsonSerializer.Serialize(new
        {
            nearbyComparisons = new[]
            {
                new { title = "MD123", landCategory = "AgriculturalDry", locality = "Modachur",
                    propertyExtent = "1 acre 41 cents", totalAskingPriceInr = 11280000, sourceUrl = url, evidenceExcerpt = excerpt }
            }
        });
        var upstream = JsonSerializer.Serialize(new
        {
            model = "claude-haiku-5-5",
            stop_reason = "end_turn",
            usage = new { server_tool_use = new { web_search_requests = 1 } },
            content = new object[]
            {
                new { type = "server_tool_use", name = "web_search", input = new { query = "Modachur Punjai land for sale" } },
                new { type = "text", text = research, citations = new[] { new { url, cited_text = excerpt } } }
            }
        });
        var parsed = ClaudeValuationProvider.ParseApiResponse(upstream, "claude-haiku-5-5", 1000, webSearchRequired: true);
        Assert.True(parsed.IsSuccess);

        var response = ValuationService.BuildValidatedResponse(new AreaMarketEstimateRequest { IncludeIndustrial = true },
            new ResolvedLocation { Locality = "Modachur", District = "Erode" }, new AreaContextInfo(), parsed, "2026-12-03");
        Assert.Equal(5, response.Categories.Count);
        var category = Assert.Single(response.Categories, row => row.Status == "Available");
        Assert.Equal("AgriculturalDry", category.Category);
        Assert.Equal(80000m, category.Central?.PerCent);
        Assert.Null(category.Low);
        Assert.Null(category.High);
        Assert.Equal(1, category.UsableComparablesCount);
        Assert.Equal(80000m, Assert.Single(response.NearbyComparisons).NormalizedPricePerCentInr);
    }

    [Theory]
    [InlineData("Modachur residential land, 1200 sq ft, ₹1500 per sq ft", "SqFt", 1500, 653400)]
    [InlineData("Modachur residential land, 1200 sq ft, ₹1500 per sq ft", "SqFt", 2000, null)]
    [InlineData("Modachur residential land, 1200 sq ft", "SqFt", 1500, null)]
    [InlineData("Modachur residential land, 1200 sq ft, ₹1500 per sq ft", "Cent", 1500, null)]
    public void NativeListing_RequiresCitationForQuotedUnitRate(
        string citation, string unit, int quotedRate, int? expectedPerCent)
    {
        const string url = "https://example.com/modachur-plot";
        var listing = new AiNearbyComparison
        {
            LandCategory = "Residential",
            Locality = "Modachur",
            PropertyExtent = "1200 sq ft",
            QuotedUnitPriceInr = quotedRate,
            OriginalPriceUnit = unit,
            SourceUrl = url,
            EvidenceExcerpt = "Modachur residential land, 1200 sq ft, ₹1500 per sq ft"
        };

        var result = ComparableEvidenceValidator.ValidateCategoryComparables("Residential", [listing],
            new ResolvedLocation { Locality = "Modachur", District = "Erode" },
            [new AiSourceReference { Url = url, CitedText = citation }], DateTime.UtcNow);

        Assert.Equal((decimal?)expectedPerCent, result.ComputedCentralPerCent);
    }

    [Theory]
    [InlineData("1 acre 41 cents", 141)]
    [InlineData("1.15 acres", 115)]
    [InlineData("2 acres 25 cents", 225)]
    [InlineData("1,500 sq.ft", 3.4435)]
    public void ExtentNormalization_ParsesWholeExtent(string text, double expected)
    {
        Assert.Equal((decimal)expected, decimal.Round(ComparableEvidenceValidator.TryParseExtentInCents(text)!.Value, 4));
    }

    [Theory]
    [InlineData("1 acre or 41 cents")]
    [InlineData("1.15 acres 41 cents")]
    [InlineData("-1 acre")]
    [InlineData("5–6 cents")]
    public void ExtentNormalization_RejectsAmbiguousOrInvalidExtent(string text)
    {
        Assert.Null(ComparableEvidenceValidator.TryParseExtentInCents(text));
    }

    [Fact]
    public void BuildValidatedResponse_DerivesNearbyPointAndAuditsUnavailableCategories()
    {
        var target = new ResolvedLocation { Locality = "Sanisanthai", District = "Erode", NearbyLocalities = ["Nearby Village"] };
        const string listingUrl = "https://example.com/farm";
        var mixedExtent = new AiNearbyComparison
        {
            Title = "Modachur agricultural land", LandType = "Agricultural land", District = "Erode",
            Locality = "Modachur", PropertyExtent = "1 acre 41 cents", OriginalExtentUnit = "Acre",
            TotalAskingPriceInr = 11_280_000m, SourceUrl = listingUrl
        };
        var residential = new AiNearbyComparison
        {
            Title = "Nearby house site", LandCategory = "Residential", Locality = "Nearby Village", District = "Namakkal",
            PropertyExtent = "10 cents", TotalAskingPriceInr = 5_000_000, SourceUrl = "https://example.com/residential"
        };
        var missingPrice = new AiNearbyComparison
        {
            Title = "Call for price", LandCategory = "Commercial", Locality = "Sanisanthai", District = "Erode",
            PropertyExtent = "8 cents", SourceUrl = "https://example.com/commercial"
        };
        var uncorroborated = new AiNearbyComparison
        {
            Title = "Unsupported price", LandCategory = "Commercial", Locality = "Sanisanthai", District = "Erode",
            PropertyExtent = "9 cents", TotalAskingPriceInr = 900_000m, SourceUrl = missingPrice.SourceUrl,
            EvidenceExcerpt = "Commercial land in Sanisanthai, 9 cents, INR 800000"
        };
        var wrongType = new AiNearbyComparison
        {
            Title = "Wrong category", LandCategory = "Commercial", LandType = "Residential plot", Locality = "Sanisanthai",
            District = "Erode", PropertyExtent = "15 cents", TotalAskingPriceInr = 800_000m, SourceUrl = missingPrice.SourceUrl
        };
        var citations = AddEvidence([residential]);
        citations.Add(new AiSourceReference { Url = missingPrice.SourceUrl!, CitedText = uncorroborated.EvidenceExcerpt });
        var result = ValuationService.BuildValidatedResponse(new AreaMarketEstimateRequest { IncludeIndustrial = true },
            target, new AreaContextInfo(), new AiValuationResult
            {
                ProviderName = "Claude",
                Categories = [new AiCategoryEstimate { LandCategory = "Residential", Status = "Unavailable" }],
                NearbyComparisons = [mixedExtent, residential, missingPrice, uncorroborated, wrongType],
                Citations = citations
            }, "2026-12-03");

        var available = Assert.Single(result.Categories, c => c.Status == "Available");
        Assert.Equal("Residential", available.Category);
        Assert.Equal("NearbyMarket", available.LocalityScope);
        Assert.Equal("Low", available.Reliability);
        Assert.Equal(500_000m, available.Central?.PerCent);
        Assert.Null(available.Low);
        Assert.Null(available.High);
        Assert.All(available.ExtentValues!, value => Assert.Null(value.LowTotalInr));

        var commercial = Assert.Single(result.Categories, c => c.Category == "Commercial");
        Assert.Equal(3, commercial.TotalCandidateCount);
        Assert.Equal(3, commercial.RejectedComparablesCount);
        Assert.Equal(0, commercial.UsableComparablesCount);
        Assert.Contains(commercial.RejectionReasons!, reason => reason.Contains("missing asking price"));
        Assert.Contains(commercial.RejectionReasons!, reason => reason.Contains("do not corroborate"));
        Assert.Contains(commercial.RejectionReasons!, reason => reason.Contains("conflicts"));
        Assert.NotEmpty(commercial.Sources!);
        var modachur = Assert.Single(result.NearbyComparisons, c => c.Locality == "Modachur");
        Assert.Equal(80_000m, modachur.NormalizedPricePerCentInr);
        Assert.Equal(false, modachur.IsValidatedEvidence);
    }

    [Fact]
    public void RegionalFallback_DoesNotMixMarketsOrManufactureARange()
    {
        var target = new ResolvedLocation { Locality = "Sanisanthai", District = "Erode" };
        var comps = new List<AiNearbyComparison>
        {
            new() { LandCategory = "Residential", Locality = "Perundurai", District = "Erode", PropertyExtent = "4 cents", TotalAskingPriceInr = 2_000_000m },
            new() { LandCategory = "Residential", Locality = "Perundurai", District = "Erode", PropertyExtent = "10 cents", TotalAskingPriceInr = 6_000_000m },
            new() { LandCategory = "Residential", Locality = "Sathyamangalam", District = "Erode", PropertyExtent = "15 cents", TotalAskingPriceInr = 800_000m,
                ApproximateDistance = "14 km from Sathyamangalam", IsVerifiedCoordinates = true }
        };
        var result = ComparableEvidenceValidator.ValidateCategoryComparables("Residential", comps, target, AddEvidence(comps), DateTime.UtcNow);
        Assert.Equal("BroaderMarket", result.LocalityScope);
        Assert.Equal("Low", result.RecommendedConfidence);
        Assert.Equal(3, result.Validated.Count);
        Assert.Equal(2, result.EstimateSample.Count);
        Assert.Equal(550_000m, result.ComputedCentralPerCent);
        Assert.Null(result.ComputedLowPerCent);
        Assert.Null(result.ComputedHighPerCent);
    }

    private static List<AiSourceReference> AddEvidence(
        IEnumerable<AiNearbyComparison> comps, IReadOnlyList<AiSourceReference>? existing = null)
    {
        var sources = existing?.ToList() ?? [];
        var allowedUrls = existing?.Select(c => c.Url).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var comp in comps)
        {
            comp.SourceUrl ??= $"https://example.com/listing-{sources.Count + 1}";
            if (allowedUrls is not null && !allowedUrls.Contains(comp.SourceUrl))
                continue;

            var label = comp.LandCategory == "AgriculturalDry" ? "Dry agricultural land" : comp.LandCategory;
            comp.EvidenceExcerpt = $"{label} in {comp.Locality}, {comp.PropertyExtent}, INR {comp.TotalAskingPriceInr:0}";
            sources.Add(new AiSourceReference { Url = comp.SourceUrl, CitedText = comp.EvidenceExcerpt });
        }
        return sources;
    }
}
