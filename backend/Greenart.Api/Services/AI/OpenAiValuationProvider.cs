using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Greenart.Api.Configuration;
using Greenart.Api.Models;

namespace Greenart.Api.Services.AI;

/// <summary>
/// OpenAI Responses API provider with built-in web_search tool and structured JSON output.
/// </summary>
public sealed class OpenAiValuationProvider(
    HttpClient httpClient,
    AiOptions aiOptions,
    ILogger<OpenAiValuationProvider> logger) : IAiValuationProvider
{
    private const string ProviderId = "OpenAI";

    public async Task<AiValuationResult> GenerateValuationAsync(
        ValuationContext context,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var model = aiOptions.OpenAI.Model;

        if (string.IsNullOrWhiteSpace(aiOptions.OpenAI.ApiKey) || string.IsNullOrWhiteSpace(model))
        {
            return Failure(AiFailureKind.MissingApiKey, "OpenAI API key or model is not configured.", model, 0);
        }

        try
        {
            var endpoint = $"{aiOptions.OpenAI.BaseUrl}/responses";
            var payload = BuildRequestPayload(context, model);

            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", aiOptions.OpenAI.ApiKey);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(aiOptions.TimeoutSeconds));

            using var response = await httpClient.SendAsync(request, cts.Token);
            var body = await response.Content.ReadAsStringAsync(cts.Token);
            sw.Stop();

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("OpenAI Responses API failed with HTTP {StatusCode} in {ElapsedMs}ms", (int)response.StatusCode, sw.ElapsedMilliseconds);
                return MapHttpFailure(response.StatusCode, model, sw.ElapsedMilliseconds);
            }

            return ParseApiResponse(body, model, sw.ElapsedMilliseconds, aiOptions.WebSearchEnabled);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            sw.Stop();
            logger.LogWarning("OpenAI valuation request timed out after {ElapsedMs}ms", sw.ElapsedMilliseconds);
            return Failure(AiFailureKind.Timeout, "OpenAI valuation request timed out.", model, sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            logger.LogWarning(ex, "OpenAI valuation request failed after {ElapsedMs}ms", sw.ElapsedMilliseconds);
            return Failure(AiFailureKind.ProviderError, "OpenAI valuation request failed.", model, sw.ElapsedMilliseconds);
        }
    }

    private object BuildRequestPayload(ValuationContext context, string model)
    {
        var tools = aiOptions.WebSearchEnabled
            ? new object[] { new { type = "web_search" } }
            : Array.Empty<object>();

        var userInstructions =
            $"{context.MasterPrompt}\n\n" +
            "Return ONLY JSON matching the requested schema. " +
            "Use exact landCategory values: Residential, Commercial, AgriculturalDry, AgriculturalWet, Industrial.";

        return new
        {
            model,
            store = false,
            max_output_tokens = aiOptions.MaxOutputTokens,
            tools,
            tool_choice = aiOptions.WebSearchEnabled ? "auto" : "none",
            input = new object[]
            {
                new
                {
                    role = "user",
                    content = userInstructions
                }
            },
            text = new
            {
                format = new
                {
                    type = "json_schema",
                    name = "greenart_land_valuation",
                    strict = true,
                    schema = BuildJsonSchema()
                }
            }
        };
    }

    internal static AiValuationResult ParseApiResponse(
        string jsonBody,
        string model,
        long elapsedMs,
        bool webSearchRequired)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonBody);
            var root = doc.RootElement;

            var status = root.TryGetProperty("status", out var statusEl) ? statusEl.GetString() ?? "unknown" : "unknown";
            var (inputTokens, outputTokens) = ExtractUsage(root);
            var (webSearchCount, webSearchFailed) = InspectWebSearchCalls(root);
            var (outputText, refusalText, citations) = ExtractMessageContentAndCitations(root);

            var diagnostics = new AiProviderDiagnostics
            {
                Provider = ProviderId,
                Model = model,
                CompletionStatus = status,
                WebSearchExecuted = webSearchCount > 0,
                WebSearchCount = webSearchCount,
                ElapsedMilliseconds = elapsedMs,
                InputTokens = inputTokens,
                OutputTokens = outputTokens
            };

            if (!string.IsNullOrWhiteSpace(refusalText))
            {
                return new AiValuationResult
                {
                    IsSuccess = false,
                    FailureKind = AiFailureKind.InvalidOrIncompleteResponse,
                    ErrorMessage = $"OpenAI refused the request: {refusalText}",
                    ProviderName = ProviderId,
                    Diagnostics = diagnostics
                };
            }

            if (!string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase))
            {
                return new AiValuationResult
                {
                    IsSuccess = false,
                    FailureKind = AiFailureKind.InvalidOrIncompleteResponse,
                    ErrorMessage = $"OpenAI response did not complete (status: {status}).",
                    ProviderName = ProviderId,
                    Diagnostics = diagnostics
                };
            }

            if (webSearchFailed || (webSearchRequired && webSearchCount == 0))
            {
                return new AiValuationResult
                {
                    IsSuccess = false,
                    FailureKind = AiFailureKind.WebSearchToolFailure,
                    ErrorMessage = webSearchFailed
                        ? "OpenAI web_search tool failed during execution."
                        : "OpenAI completed without executing live web search.",
                    ProviderName = ProviderId,
                    Diagnostics = diagnostics
                };
            }

            if (string.IsNullOrWhiteSpace(outputText))
            {
                return new AiValuationResult
                {
                    IsSuccess = false,
                    FailureKind = AiFailureKind.InvalidOrIncompleteResponse,
                    ErrorMessage = "OpenAI returned an empty valuation response.",
                    ProviderName = ProviderId,
                    Diagnostics = diagnostics
                };
            }

            if (!AiValuationJsonNormalizer.TryNormalize(outputText, ProviderId, citations, diagnostics, out var normalized, out var parseError))
            {
                return new AiValuationResult
                {
                    IsSuccess = false,
                    FailureKind = AiFailureKind.InvalidOrIncompleteResponse,
                    ErrorMessage = parseError,
                    ProviderName = ProviderId,
                    Diagnostics = diagnostics
                };
            }

            return normalized;
        }
        catch (JsonException ex)
        {
            return Failure(AiFailureKind.InvalidOrIncompleteResponse, $"Invalid JSON from OpenAI API: {ex.Message}", model, elapsedMs);
        }
    }

    private static (int? Input, int? Output) ExtractUsage(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
        {
            return (null, null);
        }

        int? input = usage.TryGetProperty("input_tokens", out var iEl) && iEl.TryGetInt32(out var iv) ? iv : null;
        int? output = usage.TryGetProperty("output_tokens", out var oEl) && oEl.TryGetInt32(out var ov) ? ov : null;
        return (input, output);
    }

    private static (int Count, bool AnyFailed) InspectWebSearchCalls(JsonElement root)
    {
        if (!root.TryGetProperty("output", out var output) || output.ValueKind != JsonValueKind.Array)
        {
            return (0, false);
        }

        var count = 0;
        var failed = false;
        foreach (var item in output.EnumerateArray())
        {
            var type = item.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;
            if (!string.Equals(type, "web_search_call", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            count++;
            var callStatus = item.TryGetProperty("status", out var sEl) ? sEl.GetString() : null;
            if (string.Equals(callStatus, "failed", StringComparison.OrdinalIgnoreCase))
            {
                failed = true;
            }
        }

        return (count, failed);
    }

    private static (string OutputText, string? RefusalText, List<AiSourceReference> Citations) ExtractMessageContentAndCitations(JsonElement root)
    {
        var sb = new StringBuilder();
        string? refusal = null;
        var citations = new List<AiSourceReference>();

        if (!root.TryGetProperty("output", out var output) || output.ValueKind != JsonValueKind.Array)
        {
            return (string.Empty, null, citations);
        }

        foreach (var item in output.EnumerateArray())
        {
            var type = item.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;
            if (!string.Equals(type, "message", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var part in content.EnumerateArray())
            {
                var partType = part.TryGetProperty("type", out var ptEl) ? ptEl.GetString() : null;
                if (string.Equals(partType, "refusal", StringComparison.OrdinalIgnoreCase))
                {
                    refusal = part.TryGetProperty("refusal", out var rEl) ? rEl.GetString() : "Request refused.";
                    continue;
                }

                if (!string.Equals(partType, "output_text", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (part.TryGetProperty("text", out var textEl))
                {
                    sb.Append(textEl.GetString());
                }

                if (part.TryGetProperty("annotations", out var annEl) && annEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var ann in annEl.EnumerateArray())
                    {
                        var annType = ann.TryGetProperty("type", out var atEl) ? atEl.GetString() : null;
                        if (!string.Equals(annType, "url_citation", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var url = ann.TryGetProperty("url", out var uEl) ? uEl.GetString() : null;
                        var title = ann.TryGetProperty("title", out var tiEl) ? tiEl.GetString() : null;
                        if (!string.IsNullOrWhiteSpace(url))
                        {
                            citations.Add(new AiSourceReference
                            {
                                Title = title ?? string.Empty,
                                Url = url
                            });
                        }
                    }
                }
            }
        }

        return (sb.ToString(), refusal, citations);
    }

    private static AiValuationResult MapHttpFailure(HttpStatusCode statusCode, string model, long elapsedMs) =>
        statusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                Failure(AiFailureKind.AuthenticationFailure, "OpenAI authentication failed. Check OPENAI_API_KEY.", model, elapsedMs),
            HttpStatusCode.TooManyRequests =>
                Failure(AiFailureKind.QuotaExhausted, "OpenAI rate limit or quota exceeded.", model, elapsedMs),
            _ =>
                Failure(AiFailureKind.ProviderError, $"OpenAI API returned HTTP {(int)statusCode}.", model, elapsedMs)
        };

    private static AiValuationResult Failure(AiFailureKind kind, string message, string? model, long elapsedMs) => new()
    {
        IsSuccess = false,
        FailureKind = kind,
        ErrorMessage = message,
        ProviderName = ProviderId,
        Diagnostics = new AiProviderDiagnostics
        {
            Provider = ProviderId,
            Model = model,
            CompletionStatus = kind.ToString(),
            ElapsedMilliseconds = elapsedMs
        }
    };

    private static object BuildJsonSchema()
    {
        var sourceSchema = new
        {
            type = "object",
            additionalProperties = false,
            properties = new
            {
                source = new { type = "string" },
                url = new { type = "string" },
                observationDate = new { type = new[] { "string", "null" } }
            },
            required = new[] { "source", "url", "observationDate" }
        };

        return new
        {
            type = "object",
            additionalProperties = false,
            properties = new
            {
                developmentAssessment = new
                {
                    type = "object",
                    additionalProperties = false,
                    properties = new
                    {
                        status = new { type = "string", @enum = new[] { "Highly Developed", "Rapidly Developing", "Moderately Developing", "Limited Development", "Unknown" } },
                        summary = new { type = new[] { "string", "null" } },
                        confidence = new { type = new[] { "string", "null" } },
                        growthIndicators = new { type = "array", items = new { type = "string" } },
                        sources = new { type = "array", items = sourceSchema }
                    },
                    required = new[] { "status", "summary", "confidence", "growthIndicators", "sources" }
                },
                categories = new
                {
                    type = "array",
                    items = new
                    {
                        type = "object",
                        additionalProperties = false,
                        properties = new
                        {
                            landCategory = new { type = "string", @enum = new[] { "Residential", "Commercial", "AgriculturalDry", "AgriculturalWet", "Industrial" } },
                            status = new { type = "string", @enum = new[] { "Available", "Unavailable" } },
                            lowPerCent = new { type = new[] { "number", "null" } },
                            centralPerCent = new { type = new[] { "number", "null" } },
                            highPerCent = new { type = new[] { "number", "null" } },
                            confidence = new { type = new[] { "string", "null" } },
                            estimationBasis = new { type = new[] { "string", "null" } },
                            sources = new { type = "array", items = sourceSchema }
                        },
                        required = new[] { "landCategory", "status", "lowPerCent", "centralPerCent", "highPerCent", "confidence", "estimationBasis", "sources" }
                    }
                },
                nearbyComparisons = new
                {
                    type = "array",
                    items = new
                    {
                        type = "object",
                        additionalProperties = false,
                        properties = new
                        {
                            locality = new { type = new[] { "string", "null" } },
                            landType = new { type = new[] { "string", "null" } },
                            approximateDistance = new { type = new[] { "string", "null" } },
                            propertyExtent = new { type = new[] { "string", "null" } },
                            totalAskingPriceInr = new { type = new[] { "number", "null" } },
                            originalPriceUnit = new { type = new[] { "string", "null" } },
                            sourceUrl = new { type = new[] { "string", "null" } },
                            listingDate = new { type = new[] { "string", "null" } }
                        },
                        required = new[] { "locality", "landType", "approximateDistance", "propertyExtent", "totalAskingPriceInr", "originalPriceUnit", "sourceUrl", "listingDate" }
                    }
                },
                locationAdvantages = new { type = "array", items = new { type = "string" } },
                marketConsiderations = new
                {
                    type = new[] { "object", "null" },
                    additionalProperties = false,
                    properties = new
                    {
                        askingPriceSummary = new { type = new[] { "string", "null" } },
                        indicativeMarketValue = new { type = new[] { "string", "null" } },
                        expectedSellingPrice = new { type = new[] { "string", "null" } },
                        buyerNegotiation = new { type = new[] { "string", "null" } },
                        sellerPricing = new { type = new[] { "string", "null" } }
                    },
                    required = new[] { "askingPriceSummary", "indicativeMarketValue", "expectedSellingPrice", "buyerNegotiation", "sellerPricing" }
                }
            },
            required = new[] { "developmentAssessment", "categories", "nearbyComparisons", "locationAdvantages", "marketConsiderations" }
        };
    }
}
