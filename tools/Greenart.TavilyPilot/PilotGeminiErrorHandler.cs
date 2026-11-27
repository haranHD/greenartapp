using System.Text.Json;
using System.Text.RegularExpressions;

internal sealed class PilotGeminiDiagnostics
{
    public bool CredentialLoaded { get; set; }
    public object? Error { get; set; }
}

internal sealed class PilotGeminiErrorHandler(PilotGeminiDiagnostics diagnostics) : DelegatingHandler
{
    private const int ErrorLimit = 16_384;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var key = request.Headers.TryGetValues("x-goog-api-key", out var values) ? values.FirstOrDefault() : null;
        diagnostics.CredentialLoaded = !string.IsNullOrWhiteSpace(key);
        diagnostics.Error = null;
        var response = await base.SendAsync(request, ct);
        if (response.IsSuccessStatusCode) return response;

        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var body = new byte[ErrorLimit + 1];
            var count = await stream.ReadAtLeastAsync(body.AsMemory(), body.Length, false, ct);
            if (count > ErrorLimit)
            {
                diagnostics.Error = "Provider error exceeded the diagnostic size limit.";
                return response;
            }
            using var document = JsonDocument.Parse(body.AsMemory(0, count));
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out var error))
                diagnostics.Error = ReadError(error, key);
        }
        catch (Exception e) when (e is JsonException or IOException or HttpRequestException or InvalidOperationException)
        {
            diagnostics.Error = "Provider error body was unavailable or malformed.";
        }
        catch (OperationCanceledException)
        {
            response.Dispose();
            throw;
        }

        return response;
    }

    private static object? ReadError(JsonElement value, string? key, int depth = 0)
    {
        if (depth > 5) return null;
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                return value.EnumerateObject().Where(property => property.Name is
                    "code" or "message" or "status" or "details" or "@type" or "reason" or
                    "violations" or "quotaMetric" or "quotaId" or "quotaValue" or "quotaDimensions" or
                    "model" or "location" or "retryDelay" or "subject" or "description")
                    .ToDictionary(property => property.Name, property => ReadError(property.Value, key, depth + 1));
            case JsonValueKind.Array:
                return value.EnumerateArray().Take(10).Select(item => ReadError(item, key, depth + 1)).ToArray();
            case JsonValueKind.Number:
                return value.TryGetInt64(out var number) ? number : null;
            case JsonValueKind.String:
                var text = value.GetString() ?? "";
                if (!string.IsNullOrEmpty(key)) text = text.Replace(key, "[redacted]", StringComparison.Ordinal);
                text = Regex.Replace(text, @"AIza[\w-]{10,}|(?i:bearer\s+[\w.-]+)", "[redacted]");
                return text[..Math.Min(3000, text.Length)];
            default:
                return null;
        }
    }
}
