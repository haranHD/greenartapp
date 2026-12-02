using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Greenart.Api.Configuration;
using Greenart.Api.Models;

namespace Greenart.Api.Services.AI;

/// <summary>
/// Anthropic Claude Messages API provider with official web_search tool and citation extraction.
/// </summary>
public sealed class ClaudeValuationProvider(
    HttpClient httpClient,
    AiOptions aiOptions,
    ILogger<ClaudeValuationProvider> logger) : IAiValuationProvider
{
    private const string ProviderId = "Claude";
    private const string AnthropicVersion = "2023-06-01";

    public async Task<AiValuationResult> GenerateValuationAsync(
        ValuationContext context,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var model = aiOptions.Anthropic.Model;

        if (string.IsNullOrWhiteSpace(aiOptions.Anthropic.ApiKey) || string.IsNullOrWhiteSpace(model))
        {
            return Failure(AiFailureKind.MissingApiKey, "Anthropic API key or model is not configured.", model, 0);
        }

        try
        {
            var endpoint = $"{aiOptions.Anthropic.BaseUrl}/messages";
            var payload = BuildRequestPayload(context, model);

            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            request.Headers.Add("x-api-key", aiOptions.Anthropic.ApiKey);
            request.Headers.Add("anthropic-version", AnthropicVersion);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(aiOptions.TimeoutSeconds));

            using var response = await httpClient.SendAsync(request, cts.Token);
            var body = await response.Content.ReadAsStringAsync(cts.Token);
            sw.Stop();

            var requestId = response.Headers.TryGetValues("request-id", out var reqIds)
                ? reqIds.FirstOrDefault()
                : null;
            var upstreamStatus = (int)response.StatusCode;

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Anthropic Messages API failed with HTTP {StatusCode} (RequestId={RequestId}) in {ElapsedMs}ms",
                    upstreamStatus, requestId ?? "none", sw.ElapsedMilliseconds);
                return MapHttpFailure(response.StatusCode, model, sw.ElapsedMilliseconds, requestId, upstreamStatus);
            }

            var parsed = ParseApiResponse(body, model, sw.ElapsedMilliseconds, aiOptions.WebSearchEnabled, requestId, upstreamStatus);
            var d = parsed.Diagnostics;
            logger.LogInformation(
                "Claude Messages API completed: Success={Success}, HttpStatus={HttpStatus}, RequestId={RequestId}, StopReason={StopReason}, WebSearchCount={WebSearchCount}, InputTokens={InputTokens}, OutputTokens={OutputTokens}, CacheCreate={CacheCreate}, CacheRead={CacheRead}, EstimatedCostUsd={EstimatedCostUsd}, ElapsedMs={ElapsedMs}",
                parsed.IsSuccess, d.UpstreamHttpStatusCode, d.RequestId ?? "none", d.CompletionStatus,
                d.WebSearchCount, d.InputTokens, d.OutputTokens, d.CacheCreationInputTokens,
                d.CacheReadInputTokens, d.EstimatedCostUsd, d.ElapsedMilliseconds);
            return parsed;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            sw.Stop();
            logger.LogWarning("Claude valuation request timed out after {ElapsedMs}ms", sw.ElapsedMilliseconds);
            return Failure(AiFailureKind.Timeout, "Claude valuation request timed out.", model, sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            logger.LogWarning(ex, "Claude valuation request failed after {ElapsedMs}ms", sw.ElapsedMilliseconds);
            return Failure(AiFailureKind.ProviderError, "Claude valuation request failed.", model, sw.ElapsedMilliseconds);
        }
    }

    internal object BuildRequestPayload(ValuationContext context, string model)
    {
        var tools = aiOptions.WebSearchEnabled
            ? new object[]
            {
                new
                {
                    type = "web_search_20250305",
                    name = "web_search",
                    max_uses = aiOptions.MaxWebSearches
                }
            }
            : Array.Empty<object>();

        var formattingGuide = """

            After completing web search, return ONLY a single compact valid JSON object (no markdown fences, no introductory text, concise estimationBasis and summary, no duplicate source URLs, and at most 5 relevant nearbyComparisons) with this exact structure:
            {
              "developmentAssessment": {
                "status": "Highly Developed | Rapidly Developing | Moderately Developing | Limited Development | Unknown",
                "summary": "string or null",
                "confidence": "Low | Moderate | High | null",
                "growthIndicators": ["string"],
                "sources": [{ "source": "string", "url": "https://...", "observationDate": "YYYY-MM-DD or null" }]
              },
              "categories": [
                {
                  "landCategory": "Residential | Commercial | AgriculturalDry | AgriculturalWet | Industrial",
                  "status": "Available | Unavailable",
                  "lowPerCent": number or null,
                  "centralPerCent": number or null,
                  "highPerCent": number or null,
                  "confidence": "Low | Moderate | High | null",
                  "estimationBasis": "string",
                  "sources": [{ "source": "string", "url": "https://...", "observationDate": "YYYY-MM-DD or null" }]
                }
              ],
              "nearbyComparisons": [
                {
                  "locality": "string or null",
                  "landType": "string or null",
                  "approximateDistance": "string or null",
                  "propertyExtent": "string or null",
                  "totalAskingPriceInr": number or null,
                  "originalPriceUnit": "string or null",
                  "sourceUrl": "string or null",
                  "listingDate": "string or null"
                }
              ],
              "locationAdvantages": ["string"],
              "marketConsiderations": {
                "askingPriceSummary": "string or null",
                "indicativeMarketValue": "string or null",
                "expectedSellingPrice": "string or null",
                "buyerNegotiation": "string or null",
                "sellerPricing": "string or null"
              }
            }
            """;

        return new
        {
            model,
            max_tokens = aiOptions.MaxOutputTokens,
            thinking = new { type = "adaptive" },
            output_config = new { effort = "medium" },
            tools,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = $"{context.MasterPrompt}\n{formattingGuide}"
                }
            }
        };
    }

    internal static AiValuationResult ParseApiResponse(
        string jsonBody,
        string model,
        long elapsedMs,
        bool webSearchRequired,
        string? requestId = null,
        int? upstreamHttpStatusCode = 200)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonBody);
            var root = doc.RootElement;

            var stopReason = root.TryGetProperty("stop_reason", out var srEl) ? srEl.GetString() ?? "unknown" : "unknown";
            var (inputTokens, outputTokens, cacheCreationTokens, cacheReadTokens) = ExtractUsage(root);
            var (textBuilder, citations, webSearchCount, toolError) = InspectContentBlocks(root);
            var estimatedCostUsd = EstimateCostUsd(model, inputTokens, outputTokens, cacheCreationTokens, cacheReadTokens, webSearchCount);

            var diagnostics = new AiProviderDiagnostics
            {
                Provider = ProviderId,
                Model = model,
                CompletionStatus = stopReason,
                WebSearchExecuted = webSearchCount > 0,
                WebSearchCount = webSearchCount,
                ElapsedMilliseconds = elapsedMs,
                InputTokens = inputTokens,
                OutputTokens = outputTokens,
                CacheCreationInputTokens = cacheCreationTokens,
                CacheReadInputTokens = cacheReadTokens,
                RequestId = requestId,
                EstimatedCostUsd = estimatedCostUsd,
                UpstreamHttpStatusCode = upstreamHttpStatusCode
            };

            if (!string.IsNullOrWhiteSpace(toolError))
            {
                return new AiValuationResult
                {
                    IsSuccess = false,
                    FailureKind = AiFailureKind.WebSearchToolFailure,
                    ErrorMessage = $"Claude web_search tool error: {toolError}",
                    ProviderName = ProviderId,
                    Diagnostics = diagnostics
                };
            }

            if (string.Equals(stopReason, "refusal", StringComparison.OrdinalIgnoreCase))
            {
                return new AiValuationResult
                {
                    IsSuccess = false,
                    FailureKind = AiFailureKind.InvalidOrIncompleteResponse,
                    ErrorMessage = "Claude refused to fulfill the valuation request.",
                    ProviderName = ProviderId,
                    Diagnostics = diagnostics
                };
            }

            if (string.Equals(stopReason, "pause_turn", StringComparison.OrdinalIgnoreCase))
            {
                return new AiValuationResult
                {
                    IsSuccess = false,
                    FailureKind = AiFailureKind.InvalidOrIncompleteResponse,
                    ErrorMessage = "Claude paused mid-turn (stop_reason 'pause_turn') before completing the valuation.",
                    ProviderName = ProviderId,
                    Diagnostics = diagnostics
                };
            }

            if (!string.Equals(stopReason, "end_turn", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(stopReason, "stop_sequence", StringComparison.OrdinalIgnoreCase))
            {
                return new AiValuationResult
                {
                    IsSuccess = false,
                    FailureKind = AiFailureKind.InvalidOrIncompleteResponse,
                    ErrorMessage = $"Claude response ended with incomplete stop_reason '{stopReason}'.",
                    ProviderName = ProviderId,
                    Diagnostics = diagnostics
                };
            }

            if (webSearchRequired && webSearchCount == 0)
            {
                return new AiValuationResult
                {
                    IsSuccess = false,
                    FailureKind = AiFailureKind.WebSearchToolFailure,
                    ErrorMessage = "Claude completed without executing live web search.",
                    ProviderName = ProviderId,
                    Diagnostics = diagnostics
                };
            }

            var outputText = textBuilder.ToString();
            if (string.IsNullOrWhiteSpace(outputText))
            {
                return new AiValuationResult
                {
                    IsSuccess = false,
                    FailureKind = AiFailureKind.InvalidOrIncompleteResponse,
                    ErrorMessage = "Claude returned an empty valuation response.",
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
            return Failure(AiFailureKind.InvalidOrIncompleteResponse, $"Invalid JSON from Claude API: {ex.Message}", model, elapsedMs);
        }
    }

    private static (int? Input, int? Output, int? CacheCreation, int? CacheRead) ExtractUsage(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
        {
            return (null, null, null, null);
        }

        int? input = usage.TryGetProperty("input_tokens", out var iEl) && iEl.TryGetInt32(out var iv) ? iv : null;
        int? output = usage.TryGetProperty("output_tokens", out var oEl) && oEl.TryGetInt32(out var ov) ? ov : null;
        int? cacheCreation = usage.TryGetProperty("cache_creation_input_tokens", out var ccEl) && ccEl.TryGetInt32(out var ccv) ? ccv : null;
        int? cacheRead = usage.TryGetProperty("cache_read_input_tokens", out var crEl) && crEl.TryGetInt32(out var crv) ? crv : null;
        return (input, output, cacheCreation, cacheRead);
    }

    internal static decimal? EstimateCostUsd(
        string? model,
        int? inputTokens,
        int? outputTokens,
        int? cacheCreationTokens,
        int? cacheReadTokens,
        int webSearchCount)
    {
        if (inputTokens is null && outputTokens is null && webSearchCount <= 0)
        {
            return null;
        }

        var m = model ?? string.Empty;
        if (!m.Contains("haiku", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var totalInputContext = (inputTokens ?? 0) + (cacheCreationTokens ?? 0) + (cacheReadTokens ?? 0);
        var isExtended = totalInputContext > 100_000;
        var inputRatePerMillion = isExtended ? 0.50m : 0.10m;
        var outputRatePerMillion = isExtended ? 2.50m : 0.50m;

        var inputCost = ((inputTokens ?? 0) / 1_000_000m) * inputRatePerMillion
                        + ((cacheCreationTokens ?? 0) / 1_000_000m) * (inputRatePerMillion * 1.25m)
                        + ((cacheReadTokens ?? 0) / 1_000_000m) * (inputRatePerMillion * 0.10m);
        var outputCost = ((outputTokens ?? 0) / 1_000_000m) * outputRatePerMillion;
        var searchCost = webSearchCount * 0.01m;

        return decimal.Round(inputCost + outputCost + searchCost, 6);
    }

    private static (StringBuilder Text, List<AiSourceReference> Citations, int WebSearchCount, string? ToolError) InspectContentBlocks(JsonElement root)
    {
        var sb = new StringBuilder();
        var citations = new List<AiSourceReference>();
        var webSearchCount = 0;
        string? toolError = null;

        if (!root.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
        {
            return (sb, citations, 0, null);
        }

        foreach (var block in content.EnumerateArray())
        {
            var type = block.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;

            if (string.Equals(type, "server_tool_use", StringComparison.OrdinalIgnoreCase))
            {
                var name = block.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                if (string.Equals(name, "web_search", StringComparison.OrdinalIgnoreCase))
                {
                    webSearchCount++;
                }
            }
            else if (string.Equals(type, "web_search_tool_result", StringComparison.OrdinalIgnoreCase))
            {
                if (block.TryGetProperty("content", out var toolContent) &&
                    toolContent.ValueKind == JsonValueKind.Object &&
                    toolContent.TryGetProperty("type", out var errTypeEl) &&
                    string.Equals(errTypeEl.GetString(), "web_search_tool_result_error", StringComparison.OrdinalIgnoreCase))
                {
                    toolError = toolContent.TryGetProperty("error_code", out var ecEl)
                        ? ecEl.GetString() ?? "web_search_tool_result_error"
                        : "web_search_tool_result_error";
                }
            }
            else if (string.Equals(type, "text", StringComparison.OrdinalIgnoreCase))
            {
                if (block.TryGetProperty("text", out var textEl))
                {
                    sb.Append(textEl.GetString());
                }

                if (block.TryGetProperty("citations", out var citEl) && citEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var cit in citEl.EnumerateArray())
                    {
                        var url = cit.TryGetProperty("url", out var uEl) ? uEl.GetString() : null;
                        var title = cit.TryGetProperty("title", out var tiEl) ? tiEl.GetString() : null;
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

        return (sb, citations, webSearchCount, toolError);
    }

    private static AiValuationResult MapHttpFailure(
        HttpStatusCode statusCode,
        string model,
        long elapsedMs,
        string? requestId = null,
        int? upstreamHttpStatusCode = null) =>
        statusCode switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                Failure(AiFailureKind.AuthenticationFailure, "Anthropic authentication failed. Check ANTHROPIC_API_KEY.", model, elapsedMs, requestId, upstreamHttpStatusCode ?? (int)statusCode),
            HttpStatusCode.TooManyRequests =>
                Failure(AiFailureKind.QuotaExhausted, "Anthropic rate limit or quota exceeded.", model, elapsedMs, requestId, upstreamHttpStatusCode ?? (int)statusCode),
            _ =>
                Failure(AiFailureKind.ProviderError, $"Anthropic API returned HTTP {(int)statusCode}.", model, elapsedMs, requestId, upstreamHttpStatusCode ?? (int)statusCode)
        };

    private static AiValuationResult Failure(
        AiFailureKind kind,
        string message,
        string? model,
        long elapsedMs,
        string? requestId = null,
        int? upstreamHttpStatusCode = null) => new()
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
            ElapsedMilliseconds = elapsedMs,
            RequestId = requestId,
            UpstreamHttpStatusCode = upstreamHttpStatusCode
        }
    };
}
