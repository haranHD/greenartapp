using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Greenart.Api.Configuration;
using Greenart.Api.Models;
using Greenart.Api.Services.Valuation;

namespace Greenart.Api.Services.Research;

public sealed class TavilyLandResearchProvider(HttpClient client, LandResearchOptions options) : ILandResearchProvider
{
    private const string ExtractQuery = "Land classification, locality, listing ID, original land extent, total price in INR and listing date.";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<LandSourceDiscoveryResult> DiscoverAsync(ResolvedLocation location, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        var diagnostics = new LandResearchDiagnostics();
        var error = options.ValidateDiscovery();
        if (error is not null)
            return new LandSourceDiscoveryResult([], diagnostics, AiFailureKind.ProviderNotConfigured, error);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(options.Tavily.TimeoutSeconds));
        var search = await SearchAsync(location, new LandSourceRegistry(options).DiscoveryHosts(),
            discoveryOnly: true, diagnostics, deadline.Token, cancellationToken);
        diagnostics.ElapsedMilliseconds = clock.ElapsedMilliseconds;
        return new LandSourceDiscoveryResult(search.Hits
            .Select(hit => new LandSourceDiscoveryHit(hit.Category, hit.Url)).Distinct().ToList(),
            diagnostics, search.Failure);
    }

    public async Task<LandResearchResult> ResearchAsync(ResolvedLocation location, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        var settings = options.Tavily;
        var diagnostics = new LandResearchDiagnostics();
        var error = options.ValidateValuationResearch();
        if (error is not null)
        {
            diagnostics.Issues.Add(error);
            return new LandResearchResult([], diagnostics, AiFailureKind.ProviderNotConfigured);
        }

        var registry = new LandSourceRegistry(options);
        var hosts = registry.ValuationHosts();
        var locality = TavilyEvidence.CleanPlace(location.Locality);
        var nearby = location.NearbyLocalities.Select(TavilyEvidence.CleanPlace).OfType<string>().Take(3).ToArray();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        var search = await SearchAsync(location, hosts, discoveryOnly: false, diagnostics, deadline.Token, cancellationToken);

        var hits = new List<Hit>();
        foreach (var hit in search.Hits)
        {
            var row = hit.Evidence!;
            var title = TavilyEvidence.CleanTitle(row.Title);
            var searchable = $"{title} {row.Content}";
            if (!TavilyEvidence.LooksLikeProperty(searchable))
                continue;
            var priority = (locality is not null && searchable.Contains(locality, StringComparison.OrdinalIgnoreCase) ? 4 : 0) +
                (nearby.Any(name => searchable.Contains(name, StringComparison.OrdinalIgnoreCase)) ? 2 : 0) +
                (TavilyEvidence.MatchesCategory(searchable, hit.Category) ? 2 : 0) +
                (TavilyEvidence.HasPrice(searchable) ? 2 : 0) + (TavilyEvidence.HasExtent(searchable) ? 2 : 0) +
                (new Uri(hit.Url).AbsolutePath.Split('/').Length >= 3 ? 1 : 0);
            hits.Add(new Hit(hit.Category, hit.Url, title, row.Content, row.PublishedDate, row.Score, priority, DateTimeOffset.UtcNow));
        }

        // Interleave categories before discarding duplicate page URLs.
        var ordered = hits.GroupBy(hit => hit.Category).SelectMany(group => group
            .OrderByDescending(hit => hit.Priority).ThenByDescending(hit => hit.Score)
            .ThenByDescending(hit => DateTimeOffset.TryParse(hit.PublishedDate, out var date) ? date : DateTimeOffset.MinValue)
            .GroupBy(hit => new Uri(hit.Url).IdnHost)
            .SelectMany(host => host.Select((hit, index) => (Hit: hit, HostRank: index)))
            .OrderBy(x => x.HostRank).ThenByDescending(x => x.Hit.Priority)
            .Select((x, rank) => (x.Hit, Rank: rank)))
            .OrderBy(x => x.Rank).Select(x => x.Hit).ToList();
        var selected = ordered.DistinctBy(hit => hit.Url, StringComparer.Ordinal)
            .Take(settings.MaxExtractUrls).ToList();
        var extracted = new Dictionary<string, string>(StringComparer.Ordinal);
        if (selected.Count > 0 && !deadline.IsCancellationRequested && !search.ProviderStopped)
        {
            diagnostics.ExtractionAttempts = selected.Count;
            var extract = await SendAsync("extract", new
            {
                urls = selected.Select(hit => hit.Url), extract_depth = settings.ExtractDepth, query = ExtractQuery,
                chunks_per_source = 5, format = "text", include_images = false, include_usage = true
            }, deadline.Token, cancellationToken);
            var selectedUrls = selected.Select(hit => hit.Url).ToHashSet(StringComparer.Ordinal);
            if (extract.Body is { } body)
            {
                diagnostics.ReportedExtractionFailures = body.FailedResults?.Count ?? 0;
                foreach (var row in body.Results)
                {
                    var url = registry.ValuationUrl(row.Url, hosts);
                    if (url is not null && selectedUrls.Contains(url) && !string.IsNullOrWhiteSpace(row.RawContent))
                        extracted.TryAdd(url, row.RawContent);
                }
                diagnostics.ExtractionSuccesses = extracted.Count;
            }
            if (extract.Failure != AiFailureKind.None)
                diagnostics.Issues.Add($"Listing extraction: {extract.Failure}.");
            else if (diagnostics.ExtractionSuccesses < diagnostics.ExtractionAttempts)
                diagnostics.Issues.Add("Some selected listing pages did not return usable extraction results.");
            AccountCredits(extract, extract.Body is null ? (decimal)Math.Ceiling(selected.Count / 5m)
                : Math.Ceiling(extract.Body.Results.Count / 5m), diagnostics, extraction: true);
        }

        var blocks = new List<LandResearchEvidence>();
        var used = new HashSet<(string Url, string Text)>();
        var inputBytes = 0;
        foreach (var hit in selected)
        {
            extracted.TryGetValue(hit.Url, out var page);
            var pageBlocks = TavilyEvidence.ListingBlocks(page).ToList();
            var sources = pageBlocks.Count > 0
                ? pageBlocks.Select(text => (Text: text, hit.Category, Provenance: "TavilyExtract"))
                : ordered.Where(x => x.Url == hit.Url).SelectMany(x => TavilyEvidence.ListingBlocks(x.Snippet)
                    .Select(text => (Text: text, x.Category, Provenance: "TavilySearchSnippet")));
            foreach (var (text, category, provenance) in sources)
            {
                if (!used.Add((hit.Url, text)))
                    continue;
                var hash = SHA256.HashData(Encoding.UTF8.GetBytes(hit.Url + "\n" + text));
                var block = new LandResearchEvidence($"E{Convert.ToHexString(hash.AsSpan(0, 12))}", hit.Url, hit.Title.Length <= 200 ? hit.Title : "",
                    text, category, locality ?? "", provenance == "TavilyExtract" ? DateTimeOffset.UtcNow : hit.RetrievedAt,
                    provenance, ComparableEvidenceValidator.ReadListingId(text));
                var bytes = JsonSerializer.SerializeToUtf8Bytes(block, Json).Length + 1;
                // Leave room for the fixed Claude instructions and minimal location context.
                if (inputBytes + bytes > 15_000)
                    continue;
                inputBytes += bytes;
                blocks.Add(block);
            }
        }

        diagnostics.EvidenceBlocks = blocks.Count;
        diagnostics.ElapsedMilliseconds = clock.ElapsedMilliseconds;
        return new LandResearchResult(blocks, diagnostics, search.Failure);
    }

    private async Task<SearchBatch> SearchAsync(ResolvedLocation location, IReadOnlySet<string> hosts, bool discoveryOnly,
        LandResearchDiagnostics diagnostics, CancellationToken deadline, CancellationToken cancellationToken)
    {
        var locality = TavilyEvidence.CleanPlace(location.Locality);
        var nearby = location.NearbyLocalities.Select(TavilyEvidence.CleanPlace).OfType<string>().Take(3).ToArray();
        var places = new[] { locality, TavilyEvidence.CleanPlace(location.TownOrMunicipality), TavilyEvidence.CleanPlace(location.Taluk), TavilyEvidence.CleanPlace(location.District),
                nearby.FirstOrDefault(), TavilyEvidence.CleanPlace(location.State) ?? "Tamil Nadu" }
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);
        var target = string.Join(' ', places);
        var alternate = ValuationPromptService.BuildAlternativeSpellings(locality).Split(',')[0].Trim();
        var queries = new (string Category, string Terms)[]
        {
            (LandCategories.Residential, "residential plots for sale, plot size and total asking price"),
            (LandCategories.Commercial, "commercial land for sale, land extent and price"),
            (LandCategories.AgriculturalDry, "dry agricultural punjai land புஞ்சை for sale acreage and price"),
            (LandCategories.AgriculturalWet, "wet agricultural nanjai land நஞ்சை for sale acreage and price"),
            (LandCategories.Industrial, "industrial land plots for sale, plot extent and asking price")
        }.Take(options.Tavily.MaxSearches).Select(x => (x.Category,
            Query: $"{target} {x.Terms}{(alternate == "None" ? "" : $" (also {alternate})")}")).ToArray();

        var settings = options.Tavily;
        using var slots = new SemaphoreSlim(settings.MaxConcurrency);
        var stopSearches = (int)AiFailureKind.None;
        var searches = await Task.WhenAll(queries.Select(async query =>
        {
            try { await slots.WaitAsync(deadline); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return (query.Category, query.Query, new Reply(null, AiFailureKind.Timeout), Sent: false);
            }

            try
            {
                var stop = (AiFailureKind)Volatile.Read(ref stopSearches);
                if (stop != AiFailureKind.None)
                    return (query.Category, query.Query, new Reply(null, stop), Sent: false);
                var searchPayload = discoveryOnly && hosts.Count == 0
                    ? (object)new
                    {
                        query = query.Query, search_depth = settings.SearchDepth, topic = "general",
                        max_results = settings.MaxResultsPerSearch, include_answer = false, include_raw_content = false,
                        include_images = false, auto_parameters = false, country = "india", include_usage = true,
                        include_published_date = false,
                        exclude_domains = new LandSourceRegistry(options).ExcludedDiscoveryHosts().ToArray()
                    }
                    : new
                    {
                        query = query.Query, search_depth = settings.SearchDepth, topic = "general",
                        max_results = settings.MaxResultsPerSearch, include_answer = false, include_raw_content = false,
                        include_images = false, auto_parameters = false, country = "india", include_usage = true,
                        include_published_date = !discoveryOnly, include_domains = hosts.ToArray(),
                        include_domains_mode = "restrict"
                    };
                var reply = await SendAsync("search", searchPayload, deadline, cancellationToken);
                if (reply.Failure is AiFailureKind.AuthenticationFailure or AiFailureKind.BillingExhausted or AiFailureKind.RateLimitExceeded)
                    Interlocked.CompareExchange(ref stopSearches, (int)reply.Failure, (int)AiFailureKind.None);
                return (query.Category, query.Query, reply, Sent: true);
            }
            finally { slots.Release(); }
        }));

        var results = new List<SearchHit>();
        var registry = new LandSourceRegistry(options);
        AiFailureKind searchFailure = AiFailureKind.None;
        foreach (var (category, query, reply, sent) in searches)
        {
            if (sent)
            {
                diagnostics.Searches++;
                diagnostics.SearchQueries.Add(query);
                AccountCredits(reply, 1, diagnostics, extraction: false);
            }
            if (reply.Failure != AiFailureKind.None)
            {
                diagnostics.FailedSearches++;
                searchFailure = reply.Failure;
                diagnostics.Issues.Add($"{category} search: {reply.Failure}.");
                continue;
            }

            foreach (var row in reply.Body!.Results.Take(settings.MaxResultsPerSearch))
            {
                var url = discoveryOnly ? registry.DiscoveryUrl(row.Url, hosts) : registry.ValuationUrl(row.Url, hosts);
                if (url is not null)
                    results.Add(new SearchHit(category, url, discoveryOnly ? null : row));
            }
        }

        return new SearchBatch(results,
            diagnostics.FailedSearches == queries.Length ? searchFailure : AiFailureKind.None,
            stopSearches != (int)AiFailureKind.None);
    }

    private async Task<Reply> SendAsync(string route, object payload, CancellationToken deadline, CancellationToken caller)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = JsonContent.Create(payload) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Tavily.ApiKey);
            using var response = await client.SendAsync(request, deadline);
            if (!response.IsSuccessStatusCode)
                return new(null, (int)response.StatusCode switch
                {
                    401 or 403 => AiFailureKind.AuthenticationFailure,
                    402 or 432 or 433 => AiFailureKind.BillingExhausted,
                    429 or 434 => AiFailureKind.RateLimitExceeded,
                    _ => AiFailureKind.ProviderError
                });
            var body = await response.Content.ReadFromJsonAsync<TavilyResponse>(Json, deadline);
            return body?.Results is not null ? new(body, AiFailureKind.None) : new(null, AiFailureKind.InvalidOrIncompleteResponse);
        }
        catch (OperationCanceledException) when (!caller.IsCancellationRequested)
        {
            return new(null, AiFailureKind.Timeout);
        }
        catch (JsonException) { return new(null, AiFailureKind.InvalidOrIncompleteResponse); }
        catch (HttpRequestException) { return new(null, AiFailureKind.ProviderError); }
    }

    private static void AccountCredits(Reply reply, decimal estimate, LandResearchDiagnostics diagnostics, bool extraction)
    {
        var reported = reply.Body?.Usage?.Credits;
        var credits = reported is >= 0 ? reported.Value :
            reply.Failure is AiFailureKind.AuthenticationFailure or AiFailureKind.BillingExhausted or AiFailureKind.RateLimitExceeded ? 0 : estimate;
        if (reported is null or < 0)
            diagnostics.CreditsEstimated = true;
        if (extraction)
            diagnostics.ExtractionCredits += credits;
        else
            diagnostics.SearchCredits += credits;
    }

    private sealed record SearchHit(string Category, string Url, TavilyRow? Evidence);
    private sealed record SearchBatch(IReadOnlyList<SearchHit> Hits, AiFailureKind Failure, bool ProviderStopped);
    private sealed record Hit(string Category, string Url, string Title, string? Snippet, string? PublishedDate,
        double Score, int Priority, DateTimeOffset RetrievedAt);
    private sealed record Reply(TavilyResponse? Body, AiFailureKind Failure);
    private sealed class TavilyResponse
    {
        public List<TavilyRow> Results { get; init; } = null!;
        [JsonPropertyName("failed_results")] public List<TavilyRow> FailedResults { get; init; } = [];
        public TavilyUsage? Usage { get; init; }
    }
    private sealed class TavilyRow
    {
        public string? Url { get; init; }
        public string? Title { get; init; }
        public string? Content { get; init; }
        public double Score { get; init; }
        [JsonPropertyName("published_date")] public string? PublishedDate { get; init; }
        [JsonPropertyName("raw_content")] public string? RawContent { get; init; }
    }
    private sealed record TavilyUsage(decimal? Credits);
}
