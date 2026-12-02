using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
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
                var errorDiagnostics = BuildHttpErrorDiagnostics(response, body, sw.ElapsedMilliseconds);
                logger.LogWarning(
                    "OpenAI Responses API failed with HTTP {StatusCode} in {ElapsedMs}ms (x-request-id={RequestId}, cf-ray={CfRay}, errorCode={ErrorCode}, errorMessage={ErrorMessage}, body={SanitizedBody})",
                    (int)response.StatusCode,
                    sw.ElapsedMilliseconds,
                    errorDiagnostics.RequestId ?? "none",
                    errorDiagnostics.CfRay ?? "none",
                    errorDiagnostics.ProviderErrorCode ?? "none",
                    errorDiagnostics.ProviderErrorMessage ?? "none",
                    errorDiagnostics.SanitizedBody ?? "empty");
                return MapHttpFailure(response.StatusCode, model, sw.ElapsedMilliseconds, errorDiagnostics);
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

    internal sealed record HttpErrorDiagnostics(
        string? RequestId,
        string? CfRay,
        string? ProviderErrorCode,
        string? ProviderErrorMessage,
        string? SanitizedBody);

    internal static HttpErrorDiagnostics BuildHttpErrorDiagnostics(HttpResponseMessage response, string? rawBody, long elapsedMs)
    {
        var requestId = TryGetHeader(response, "x-request-id");
        var cfRay = TryGetHeader(response, "cf-ray");
        var sanitizedBody = SanitizeErrorBody(rawBody);
        var (errorCode, errorMessage) = ExtractProviderError(rawBody);

        return new HttpErrorDiagnostics(
            requestId,
            cfRay,
            errorCode,
            SanitizeErrorBody(errorMessage),
            sanitizedBody);
    }

    private static string? TryGetHeader(HttpResponseMessage response, string headerName)
    {
        if (response.Headers.TryGetValues(headerName, out var values))
        {
            var first = values.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(first))
            {
                return first.Trim();
            }
        }

        if (response.Content.Headers.TryGetValues(headerName, out var contentValues))
        {
            var first = contentValues.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(first))
            {
                return first.Trim();
            }
        }

        return null;
    }

    private static (string? Code, string? Message) ExtractProviderError(string? rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return (null, null);
        }

        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            if (!doc.RootElement.TryGetProperty("error", out var errorEl) || errorEl.ValueKind != JsonValueKind.Object)
            {
                return (null, null);
            }

            var code = errorEl.TryGetProperty("code", out var cEl) && cEl.ValueKind == JsonValueKind.String
                ? cEl.GetString()
                : (errorEl.TryGetProperty("type", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString() : null);
            var message = errorEl.TryGetProperty("message", out var mEl) && mEl.ValueKind == JsonValueKind.String
                ? mEl.GetString()
                : null;
            return (code, message);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static string? SanitizeErrorBody(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var redacted = Regex.Replace(raw, @"sk-[A-Za-z0-9_\-]+", "[REDACTED_KEY]");
        redacted = Regex.Replace(redacted, @"Bearer\s+[A-Za-z0-9._\-]+", "Bearer [REDACTED]", RegexOptions.IgnoreCase);
        redacted = Regex.Replace(redacted, @"\s+", " ").Trim();
        return redacted.Length > 800 ? redacted[..800] + "..." : redacted;
    }

    internal static AiValuationResult MapHttpFailure(
        HttpStatusCode statusCode,
        string model,
        long elapsedMs,
        HttpErrorDiagnostics? diag = null)
    {
        var diagnosticSuffix = FormatDiagnosticSuffix(diag);
        var code = diag?.ProviderErrorCode ?? string.Empty;
        var message = diag?.ProviderErrorMessage ?? string.Empty;

        switch (statusCode)
        {
            case HttpStatusCode.Unauthorized:
            case HttpStatusCode.Forbidden:
                return Failure(AiFailureKind.AuthenticationFailure, $"OpenAI authentication failed. Check OPENAI_API_KEY.{diagnosticSuffix}", model, elapsedMs);
            case HttpStatusCode.PaymentRequired:
                return Failure(AiFailureKind.BillingExhausted, $"OpenAI billing or credit balance is exhausted.{diagnosticSuffix}", model, elapsedMs);
            case HttpStatusCode.TooManyRequests:
                if (IsBillingExhausted(code, message))
                {
                    return Failure(AiFailureKind.BillingExhausted, $"OpenAI billing or credit balance is exhausted.{diagnosticSuffix}", model, elapsedMs);
                }

                return Failure(AiFailureKind.RateLimitExceeded, $"OpenAI API rate limit exceeded.{diagnosticSuffix}", model, elapsedMs);
            case HttpStatusCode.NotFound:
                return Failure(AiFailureKind.ModelUnavailable, $"OpenAI model '{model}' is unavailable or not found.{diagnosticSuffix}", model, elapsedMs);
            case HttpStatusCode.BadRequest when IsModelUnavailable(code, message):
                return Failure(AiFailureKind.ModelUnavailable, $"OpenAI model '{model}' is unavailable or unsupported for this request.{diagnosticSuffix}", model, elapsedMs);
            default:
                var numericCode = (int)statusCode;
                var kind = numericCode >= 500 ? AiFailureKind.UpstreamServerError : AiFailureKind.ProviderError;
                var prefix = numericCode >= 500
                    ? $"OpenAI upstream server error (HTTP {numericCode}, {elapsedMs}ms)."
                    : $"OpenAI API returned HTTP {numericCode} ({elapsedMs}ms).";
                return Failure(kind, $"{prefix}{diagnosticSuffix}", model, elapsedMs);
        }
    }

    private static bool IsBillingExhausted(string code, string message) =>
        code.Contains("credit_balance_exhausted", StringComparison.OrdinalIgnoreCase) ||
        code.Contains("insufficient_quota", StringComparison.OrdinalIgnoreCase) ||
        code.Contains("billing", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("credits remaining", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("billing", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("insufficient_quota", StringComparison.OrdinalIgnoreCase);

    private static bool IsModelUnavailable(string code, string message) =>
        code.Contains("model_not_found", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("does not exist", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("model", StringComparison.OrdinalIgnoreCase) && message.Contains("not", StringComparison.OrdinalIgnoreCase);

    private static string FormatDiagnosticSuffix(HttpErrorDiagnostics? diag)
    {
        if (diag is null)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(diag.ProviderErrorCode))
        {
            parts.Add($"code={diag.ProviderErrorCode}");
        }
        if (!string.IsNullOrWhiteSpace(diag.ProviderErrorMessage))
        {
            parts.Add($"message={diag.ProviderErrorMessage}");
        }
        if (!string.IsNullOrWhiteSpace(diag.RequestId))
        {
            parts.Add($"x-request-id={diag.RequestId}");
        }
        if (!string.IsNullOrWhiteSpace(diag.CfRay))
        {
            parts.Add($"cf-ray={diag.CfRay}");
        }
        if (string.IsNullOrWhiteSpace(diag.ProviderErrorMessage) && !string.IsNullOrWhiteSpace(diag.SanitizedBody))
        {
            parts.Add($"body={diag.SanitizedBody}");
        }

        return parts.Count > 0 ? " " + string.Join(" ", parts) : string.Empty;
    }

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
