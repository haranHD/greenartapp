using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;

namespace Greenart.Infrastructure.Services;

public sealed record TavilyHit(string Url, string Content, string? Title = null);
public sealed record TavilySearchResult(string Status, int? HttpStatus, TimeSpan Elapsed,
    int? Credits, TimeSpan? RetryAfter, IReadOnlyList<TavilyHit> Hits);
public sealed record TavilyExtractResult(string Status, int? HttpStatus, TimeSpan Elapsed, int? Credits,
    TimeSpan? RetryAfter, int ExtractedSources);

public sealed class TavilySearchService(HttpClient http, IConfiguration config)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private const int ResponseLimit = 512 * 1024;
    private static readonly Uri Endpoint = new("https://api.tavily.com/search");
    private static readonly Uri ExtractEndpoint = new("https://api.tavily.com/extract");
    public bool IsConfigured => !string.IsNullOrWhiteSpace(config["TAVILY_API_KEY"]);

    public async Task<TavilySearchResult> SearchAsync(string query, IReadOnlyList<string>? domains, CancellationToken ct,
        IReadOnlyList<string>? excludedDomains = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        if (query.Length > 400) throw new ArgumentException("Search query exceeds 400 characters.", nameof(query));

        var limit = Limit("MaxResults", 5, 1, 10);
        var payload = new Dictionary<string, object>
        {
            ["query"] = query, ["search_depth"] = "basic", ["max_results"] = limit,
            ["include_usage"] = true, ["include_answer"] = false, ["include_raw_content"] = false, ["auto_parameters"] = false
        };
        if (domains is { Count: > 0 }) payload["include_domains"] = domains;
        if (excludedDomains is { Count: > 0 }) payload["exclude_domains"] = excludedDomains;
        var result = await PostAsync<SearchBody>(Endpoint, payload, ct);
        var hits = result.Body?.Results?.OfType<TavilyHit>()
            .Where(hit => !string.IsNullOrWhiteSpace(hit.Url) && hit.Content != null).Take(limit).ToArray();
        return new(hits == null && result.Status == "Success" ? "InvalidResponse" : result.Status,
            result.HttpStatus, result.Elapsed, result.Body?.Usage?.Credits, result.RetryAfter, hits ?? []);
    }

    internal async Task<(TavilyExtractResult Summary, TavilyHit[] Sources)> ExtractAsync(string[] urls, CancellationToken ct)
    {
        if (urls.Length is < 1 or > TavilyMarketPilot.MaxSources || urls.Any(u => !TavilyMarketPilot.SafePilotUrl(u)))
            throw new ArgumentException("Extract requires a bounded list of exact HTTPS source URLs.", nameof(urls));

        var result = await PostAsync<ExtractBody>(ExtractEndpoint, new
        {
            urls, extract_depth = "basic", format = "text", include_usage = true
        }, ct);
        var sources = result.Body?.Results?.OfType<ExtractHit>()
            .Where(hit => urls.Contains(hit.Url, StringComparer.Ordinal) && !string.IsNullOrWhiteSpace(hit.RawContent))
            .GroupBy(hit => hit.Url, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .Select(group => new TavilyHit(group.Key, group.Single().RawContent)).ToArray();
        var status = result.Status == "Success" ? sources switch
        {
            null => "InvalidResponse",
            { Length: 0 } => "NoEligibleExtracts",
            _ => "Success"
        } : result.Status;
        return (new(status, result.HttpStatus, result.Elapsed, result.Body?.Usage?.Credits, result.RetryAfter,
            sources?.Length ?? 0), sources ?? []);
    }

    private async Task<ProviderResult<T>> PostAsync<T>(Uri endpoint, object payload, CancellationToken ct) where T : class
    {
        var watch = Stopwatch.StartNew();
        int? httpStatus = null;
        ProviderResult<T> Result(string status, TimeSpan? retryAfter = null, T? body = null) =>
            new(status, httpStatus, watch.Elapsed, retryAfter, body);

        var key = config["TAVILY_API_KEY"]?.Trim();
        if (string.IsNullOrWhiteSpace(key)) return Result("NotConfigured");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(Limit("TimeoutSeconds", 15, 1, 60)));
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = JsonContent.Create(payload);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            httpStatus = (int)response.StatusCode;
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retry = response.Headers.RetryAfter;
                var delay = retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow);
                return Result("RateLimited", retryAfter: delay is { Ticks: >= 0 } ? delay : null);
            }
            if (!response.IsSuccessStatusCode) return Result("ProviderError");

            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(chunk, deadline.Token)) > 0)
            {
                if (buffer.Length + read > ResponseLimit) return Result("OversizeResponse");
                buffer.Write(chunk, 0, read);
            }
            var body = JsonSerializer.Deserialize<T>(buffer.ToArray(), WebJson);
            return body == null ? Result("InvalidResponse") : Result("Success", body: body);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Result("Timeout"); }
        catch (HttpRequestException) { return Result("TransportError"); }
        catch (IOException) { return Result("TransportError"); }
        catch (JsonException) { return Result("InvalidResponse"); }
    }

    private int Limit(string name, int fallback, int min, int max) =>
        int.TryParse(config[$"Tavily:{name}"], out var value) ? Math.Clamp(value, min, max) : fallback;

    private sealed record SearchBody([property: JsonPropertyName("results")] TavilyHit?[]? Results, SearchUsage? Usage);
    private sealed record ExtractBody(ExtractHit?[]? Results, SearchUsage? Usage);
    private sealed record ExtractHit(string Url, [property: JsonPropertyName("raw_content")] string RawContent);
    private sealed record SearchUsage(int? Credits);
    private sealed record ProviderResult<T>(string Status, int? HttpStatus, TimeSpan Elapsed, TimeSpan? RetryAfter, T? Body);
}
