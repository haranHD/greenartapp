using System.Text.Json;
using System.Net;
using System.Net.Http;
using Greenart.Api.Configuration;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Models;
using Greenart.Api.Services.AI;
using Greenart.Api.Services.Location;
using Greenart.Api.Services.Valuation;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Greenart.Api.Tests;

public sealed class AiProviderSelectionAndParsingTests
{
    [Fact]
    public void ValidateSelectedProvider_WhenUnset_DoesNotAutoSelectPaidProvider()
    {
        var options = new AiOptions { Provider = "" };

        var (isValid, error) = options.ValidateSelectedProvider();

        Assert.False(isValid);
        Assert.Equal(SelectedAiProvider.None, options.GetSelectedProvider());
        Assert.Contains("AI_PROVIDER is not configured", error);
    }

    [Fact]
    public void ProviderSelector_SelectsOnlyOpenAiWithoutRequiringAnthropicKey()
    {
        var options = new AiOptions
        {
            Provider = "OpenAI",
            OpenAI = new OpenAiProviderOptions { ApiKey = "sk-test", Model = "gpt-test" },
            Anthropic = new AnthropicProviderOptions { ApiKey = "", Model = "" }
        };

        var openAi = new OpenAiValuationProvider(new HttpClient(), options, NullLogger<OpenAiValuationProvider>.Instance);
        var claude = new ClaudeValuationProvider(new HttpClient(), options, NullLogger<ClaudeValuationProvider>.Instance);
        var selector = new AiProviderSelector(options, openAi, claude);

        var (selected, failureKind, error) = selector.SelectConfiguredProvider();

        Assert.Null(error);
        Assert.Equal(AiFailureKind.None, failureKind);
        Assert.IsType<OpenAiValuationProvider>(selected);
    }

    [Fact]
    public void ProviderSelector_SelectsOnlyClaudeWithoutRequiringOpenAiKey()
    {
        var options = new AiOptions
        {
            Provider = "Claude",
            OpenAI = new OpenAiProviderOptions { ApiKey = "", Model = "" },
            Anthropic = new AnthropicProviderOptions { ApiKey = "sk-ant-test", Model = "claude-test" }
        };

        var openAi = new OpenAiValuationProvider(new HttpClient(), options, NullLogger<OpenAiValuationProvider>.Instance);
        var claude = new ClaudeValuationProvider(new HttpClient(), options, NullLogger<ClaudeValuationProvider>.Instance);
        var selector = new AiProviderSelector(options, openAi, claude);

        var (selected, failureKind, error) = selector.SelectConfiguredProvider();

        Assert.Null(error);
        Assert.Equal(AiFailureKind.None, failureKind);
        Assert.IsType<ClaudeValuationProvider>(selected);
    }

    [Fact]
    public void OpenAiParseApiResponse_ExtractsWebSearchCitationsAndStructuredCategories()
    {
        const string json = """
        {
          "status": "completed",
          "usage": { "input_tokens": 1200, "output_tokens": 450 },
          "output": [
            { "type": "web_search_call", "status": "completed" },
            {
              "type": "message",
              "content": [
                {
                  "type": "output_text",
                  "text": "{\"developmentAssessment\":{\"status\":\"Moderately Developing\",\"summary\":\"Growing residential corridor\",\"confidence\":\"Moderate\",\"growthIndicators\":[\"NH-544 access\"],\"sources\":[{\"source\":\"99acres\",\"url\":\"https://www.99acres.com/sample\",\"observationDate\":null}]},\"categories\":[{\"landCategory\":\"Residential\",\"status\":\"Available\",\"lowPerCent\":250000,\"centralPerCent\":350000,\"highPerCent\":450000,\"confidence\":\"Moderate\",\"estimationBasis\":\"Active listings near Bhavani\",\"sources\":[{\"source\":\"99acres\",\"url\":\"https://www.99acres.com/sample\",\"observationDate\":null}]}],\"nearbyComparisons\":[],\"locationAdvantages\":[\"NH-544 connectivity\"],\"marketConsiderations\":null}",
                  "annotations": [
                    { "type": "url_citation", "url": "https://www.99acres.com/sample", "title": "99acres Bhavani" }
                  ]
                }
              ]
            }
          ]
        }
        """;

        var result = OpenAiValuationProvider.ParseApiResponse(json, "gpt-test", 850, webSearchRequired: true);

        Assert.True(result.IsSuccess);
        Assert.True(result.Diagnostics.WebSearchExecuted);
        Assert.Equal(1, result.Diagnostics.WebSearchCount);
        Assert.Single(result.Categories);
        Assert.Equal("Residential", result.Categories[0].LandCategory);
        Assert.Equal(350000m, result.Categories[0].CentralPerCent);
    }

    [Fact]
    public void OpenAiParseApiResponse_FailsWhenWebSearchNotExecuted()
    {
        const string json = """
        {
          "status": "completed",
          "output": [
            {
              "type": "message",
              "content": [{ "type": "output_text", "text": "{}" }]
            }
          ]
        }
        """;

        var result = OpenAiValuationProvider.ParseApiResponse(json, "gpt-test", 100, webSearchRequired: true);

        Assert.False(result.IsSuccess);
        Assert.Equal(AiFailureKind.WebSearchToolFailure, result.FailureKind);
    }

    [Fact]
    public void ClaudeParseApiResponse_ExtractsCitationsAndHandlesToolErrorOnHttp200()
    {
        const string okJson = """
        {
          "stop_reason": "end_turn",
          "usage": { "input_tokens": 900, "output_tokens": 380 },
          "content": [
            { "type": "server_tool_use", "name": "web_search" },
            { "type": "web_search_tool_result", "content": [] },
            {
              "type": "text",
              "text": "{\"developmentAssessment\":{\"status\":\"Rapidly Developing\",\"summary\":\"Expanding town\",\"confidence\":\"Moderate\",\"growthIndicators\":[\"Bypass road\"],\"sources\":[]},\"categories\":[{\"landCategory\":\"AgriculturalDry\",\"status\":\"Available\",\"lowPerCent\":100000,\"centralPerCent\":150000,\"highPerCent\":200000,\"confidence\":\"Low\",\"estimationBasis\":\"Two local listings\",\"sources\":[]}],\"nearbyComparisons\":[],\"locationAdvantages\":[],\"marketConsiderations\":null}",
              "citations": [
                { "type": "web_search_result_location", "url": "https://www.magicbricks.com/sample", "title": "MagicBricks" }
              ]
            }
          ]
        }
        """;

        var okResult = ClaudeValuationProvider.ParseApiResponse(okJson, "claude-test", 620, webSearchRequired: true);
        Assert.True(okResult.IsSuccess);
        Assert.True(okResult.Diagnostics.WebSearchExecuted);
        Assert.Single(okResult.Categories);
        Assert.Single(okResult.Categories[0].Sources);

        const string errJson = """
        {
          "stop_reason": "end_turn",
          "content": [
            { "type": "server_tool_use", "name": "web_search" },
            { "type": "web_search_tool_result", "content": { "type": "web_search_tool_result_error", "error_code": "max_uses_exceeded" } }
          ]
        }
        """;

        var errResult = ClaudeValuationProvider.ParseApiResponse(errJson, "claude-test", 300, webSearchRequired: true);
        Assert.False(errResult.IsSuccess);
        Assert.Equal(AiFailureKind.WebSearchToolFailure, errResult.FailureKind);
    }

    [Fact]
    public void LocationService_ParsesGoogleGeocodingAndLeavesMissingFieldsNull()
    {
        const string geocodeJson = """
        [
          {
            "formatted_address": "Bhavani, Tamil Nadu 638301, India",
            "address_components": [
              { "long_name": "Bhavani", "types": ["locality", "political"] },
              { "long_name": "Erode", "types": ["administrative_area_level_2", "political"] },
              { "long_name": "Tamil Nadu", "types": ["administrative_area_level_1", "political"] },
              { "long_name": "India", "types": ["country", "political"] },
              { "long_name": "638301", "types": ["postal_code"] }
            ]
          }
        ]
        """;

        using var doc = JsonDocument.Parse(geocodeJson);
        var resolved = LocationService.ParseGeocodingResults(11.4471, 77.6840, doc.RootElement);

        Assert.True(resolved.IsResolved);
        Assert.Equal(11.4471, resolved.Latitude);
        Assert.Equal(77.6840, resolved.Longitude);
        Assert.Equal("Bhavani", resolved.Locality);
        Assert.Null(resolved.Taluk);
        Assert.Equal("Erode", resolved.District);
        Assert.Equal("Tamil Nadu", resolved.State);
        Assert.Equal("638301", resolved.PostalCode);
    }

    [Fact]
    public void ValuationService_ValidatesCategoriesIndependentlyAndPreservesMobileContract()
    {
        var request = new AreaMarketEstimateRequest
        {
            Latitude = 11.4471,
            Longitude = 77.6840,
            IncludeIndustrial = false
        };
        var location = new ResolvedLocation
        {
            Latitude = 11.4471,
            Longitude = 77.6840,
            Locality = "Bhavani",
            District = "Erode",
            State = "Tamil Nadu",
            IsResolved = true
        };
        var aiResult = new AiValuationResult
        {
            IsSuccess = true,
            ProviderName = "OpenAI",
            Categories =
            [
                new AiCategoryEstimate
                {
                    LandCategory = LandCategories.Residential,
                    Status = "Available",
                    LowPerCent = 200000m,
                    CentralPerCent = 300000m,
                    HighPerCent = 400000m,
                    Confidence = "Moderate",
                    EstimationBasis = "Active residential plot listings",
                    Sources = [new AiSourceReference { Title = "99acres", Url = "https://www.99acres.com/bhavani" }]
                },
                new AiCategoryEstimate
                {
                    LandCategory = LandCategories.Commercial,
                    Status = "Available",
                    LowPerCent = 500000m,
                    CentralPerCent = 400000m, // Invalid: central < low
                    HighPerCent = 600000m,
                    Confidence = "Low",
                    Sources = [new AiSourceReference { Title = "99acres", Url = "https://www.99acres.com/bhavani" }]
                }
            ]
        };

        var response = ValuationService.BuildValidatedResponse(
            request,
            location,
            new AreaContextInfo(),
            aiResult,
            "2026-11-30");

        Assert.False(response.IsSynthetic);
        Assert.Equal(5, response.Categories.Count);

        var residential = response.Categories.Single(c => c.Category == LandCategories.Residential);
        Assert.Equal("Available", residential.Status);
        Assert.Equal("AdvertisedAskingPrice", residential.SourceCategory);
        Assert.Equal("Live", residential.Origin);
        Assert.Null(residential.ExpiresUtc);
        Assert.NotNull(residential.Central);
        Assert.Equal("AreaLevelAskingRates", residential.Coverage?.Policy);
        Assert.Equal(12, residential.ExtentValues?.Count);

        var commercial = response.Categories.Single(c => c.Category == LandCategories.Commercial);
        Assert.Equal("Unavailable", commercial.Status);
        Assert.Null(commercial.Central);

        var industrial = response.Categories.Single(c => c.Category == LandCategories.Industrial);
        Assert.Equal("Unavailable", industrial.Status);
    }

    [Fact]
    public void OpenAiMapHttpFailure_DistinguishesBillingRateLimitModelAuthAndUpstreamErrors()
    {
        var billing = OpenAiValuationProvider.MapHttpFailure(
            HttpStatusCode.TooManyRequests,
            "gpt-5.4-mini",
            1200,
            new OpenAiValuationProvider.HttpErrorDiagnostics("req_1", "ray_1", "credit_balance_exhausted", "You have no credits remaining.", null));
        Assert.Equal(AiFailureKind.BillingExhausted, billing.FailureKind);
        Assert.Contains("x-request-id=req_1", billing.ErrorMessage);
        Assert.Contains("cf-ray=ray_1", billing.ErrorMessage);

        var rateLimit = OpenAiValuationProvider.MapHttpFailure(
            HttpStatusCode.TooManyRequests,
            "gpt-5.4-mini",
            800,
            new OpenAiValuationProvider.HttpErrorDiagnostics("req_2", null, "rate_limit_exceeded", "Rate limit reached for RPM.", null));
        Assert.Equal(AiFailureKind.RateLimitExceeded, rateLimit.FailureKind);

        var auth = OpenAiValuationProvider.MapHttpFailure(HttpStatusCode.Unauthorized, "gpt-5.4-mini", 300);
        Assert.Equal(AiFailureKind.AuthenticationFailure, auth.FailureKind);

        var modelUnavailable = OpenAiValuationProvider.MapHttpFailure(HttpStatusCode.NotFound, "gpt-5.4-mini", 400);
        Assert.Equal(AiFailureKind.ModelUnavailable, modelUnavailable.FailureKind);

        var upstream520 = OpenAiValuationProvider.MapHttpFailure(
            (HttpStatusCode)520,
            "gpt-5.4-mini",
            25600,
            new OpenAiValuationProvider.HttpErrorDiagnostics(null, "ray_520", null, null, "Cloudflare origin error"));
        Assert.Equal(AiFailureKind.UpstreamServerError, upstream520.FailureKind);
        Assert.Contains("HTTP 520", upstream520.ErrorMessage);
        Assert.Contains("cf-ray=ray_520", upstream520.ErrorMessage);
    }

    [Fact]
    public void OpenAiBuildHttpErrorDiagnostics_CapturesHeadersAndRedactsSecrets()
    {
        using var response = new HttpResponseMessage((HttpStatusCode)520);
        response.Headers.Add("x-request-id", "req_test_123");
        response.Headers.Add("cf-ray", "abc123-MAA");

        var rawBody = """{"error":{"code":"server_error","message":"Upstream failed for Bearer sk-proj-secret123456"}}""";
        var diag = OpenAiValuationProvider.BuildHttpErrorDiagnostics(response, rawBody, 5000);

        Assert.Equal("req_test_123", diag.RequestId);
        Assert.Equal("abc123-MAA", diag.CfRay);
        Assert.Equal("server_error", diag.ProviderErrorCode);
        Assert.DoesNotContain("sk-proj-secret123456", diag.ProviderErrorMessage ?? string.Empty);
        Assert.DoesNotContain("sk-proj-secret123456", diag.SanitizedBody ?? string.Empty);
    }

    [Fact]
    public void ClaudeBuildRequestPayload_UsesAdaptiveThinkingMediumEffortAndNoLegacySamplingParams()
    {
        var options = new AiOptions
        {
            Provider = "Claude",
            WebSearchEnabled = true,
            MaxWebSearches = 5,
            MaxOutputTokens = 16384,
            Anthropic = new AnthropicProviderOptions { ApiKey = "sk-ant-test", Model = "claude-haiku-5-5" }
        };
        var provider = new ClaudeValuationProvider(new HttpClient(), options, NullLogger<ClaudeValuationProvider>.Instance);
        var ctx = new ValuationContext
        {
            Location = new ResolvedLocation { Latitude = 11.3410, Longitude = 77.7172, Locality = "Erode", District = "Erode", State = "Tamil Nadu", IsResolved = true },
            AreaContext = new AreaContextInfo { IsAvailable = true, PromptSummary = "Erode bus stand 2 km" },
            MasterPrompt = "Test master prompt",
            ResearchDate = "2026-12-02",
            IncludeIndustrial = true
        };

        var json = JsonSerializer.Serialize(provider.BuildRequestPayload(ctx, "claude-haiku-5-5"));
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("claude-haiku-5-5", root.GetProperty("model").GetString());
        Assert.Equal(16384, root.GetProperty("max_tokens").GetInt32());
        Assert.Equal("adaptive", root.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal("medium", root.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.Equal("web_search_20250305", root.GetProperty("tools")[0].GetProperty("type").GetString());
        Assert.Equal(5, root.GetProperty("tools")[0].GetProperty("max_uses").GetInt32());
        Assert.False(root.TryGetProperty("temperature", out _));
        Assert.False(root.TryGetProperty("top_p", out _));
        Assert.False(root.TryGetProperty("top_k", out _));
    }

    [Theory]
    [InlineData("max_tokens")]
    [InlineData("pause_turn")]
    public void ClaudeParseApiResponse_CapturesUsageAndCostOnIncompleteStopReason(string stopReason)
    {
        var json = $$"""
        {
          "stop_reason": "{{stopReason}}",
          "usage": {
            "input_tokens": 12000,
            "output_tokens": 8000,
            "cache_creation_input_tokens": 2000,
            "cache_read_input_tokens": 1000
          },
          "content": [
            { "type": "server_tool_use", "name": "web_search" },
            { "type": "server_tool_use", "name": "web_search" },
            { "type": "text", "text": "{\"partial\":true" }
          ]
        }
        """;

        var result = ClaudeValuationProvider.ParseApiResponse(
            json, "claude-haiku-5-5", 14500, webSearchRequired: true, requestId: "req_haiku_01", upstreamHttpStatusCode: 200);

        Assert.False(result.IsSuccess);
        Assert.Equal(AiFailureKind.InvalidOrIncompleteResponse, result.FailureKind);
        Assert.Equal(stopReason, result.Diagnostics.CompletionStatus);
        Assert.Equal("req_haiku_01", result.Diagnostics.RequestId);
        Assert.Equal(200, result.Diagnostics.UpstreamHttpStatusCode);
        Assert.Equal(12000, result.Diagnostics.InputTokens);
        Assert.Equal(8000, result.Diagnostics.OutputTokens);
        Assert.Equal(2000, result.Diagnostics.CacheCreationInputTokens);
        Assert.Equal(1000, result.Diagnostics.CacheReadInputTokens);
        Assert.Equal(2, result.Diagnostics.WebSearchCount);
        Assert.NotNull(result.Diagnostics.EstimatedCostUsd);
        Assert.True(result.Diagnostics.EstimatedCostUsd > 0m);
    }
}
