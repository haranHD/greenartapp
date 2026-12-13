using System.Text;
using System.Text.Json;
using Greenart.Api.Configuration;
using Greenart.Api.Models;
using Microsoft.Extensions.Options;

namespace Greenart.Api.Services.Location;

public interface IAreaContextService
{
    Task<AreaContextInfo> CollectAsync(
        ResolvedLocation location,
        CancellationToken cancellationToken = default);
}

public sealed class AreaContextService(
    HttpClient httpClient,
    IOptions<GoogleMapsOptions> options,
    ILogger<AreaContextService> logger) : IAreaContextService
{
    private readonly GoogleMapsOptions _options = options.Value;

    public async Task<AreaContextInfo> CollectAsync(
        ResolvedLocation location,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.PlacesKey))
        {
            return new AreaContextInfo
            {
                IsAvailable = false,
                PromptSummary = "Optional Google Places surrounding-area context is unavailable (API key not configured). Continue using resolved coordinates and live web search."
            };
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 3, 30)));

            // Bounded queries across 1 km, 5 km, and 10 km rings.
            var immediateTask = SearchNearbyAsync(
                location.Latitude,
                location.Longitude,
                _options.ImmediateRadiusMeters,
                ["school", "hospital", "bus_station", "supermarket"],
                5,
                cts.Token);

            var nearbyTask = SearchNearbyAsync(
                location.Latitude,
                location.Longitude,
                _options.NearbyRadiusMeters,
                ["university", "train_station", "shopping_mall", "bank"],
                5,
                cts.Token);

            var majorTask = SearchNearbyAsync(
                location.Latitude,
                location.Longitude,
                _options.MajorRadiusMeters,
                ["transit_station", "local_government_office"],
                4,
                cts.Token);

            await Task.WhenAll(immediateTask, nearbyTask, majorTask);

            var immediate = await immediateTask;
            var nearby = await nearbyTask;
            var major = await majorTask;

            var highlights = new List<string>();
            if (immediate.Count > 0)
            {
                highlights.Add($"Within {_options.ImmediateRadiusMeters / 1000.0:0.#} km: {string.Join(", ", immediate)}");
            }

            if (nearby.Count > 0)
            {
                highlights.Add($"Within {_options.NearbyRadiusMeters / 1000.0:0.#} km: {string.Join(", ", nearby)}");
            }

            if (major.Count > 0)
            {
                highlights.Add($"Within {_options.MajorRadiusMeters / 1000.0:0.#} km: {string.Join(", ", major)}");
            }

            if (highlights.Count == 0)
            {
                return new AreaContextInfo
                {
                    IsAvailable = false,
                    PromptSummary = "No nearby Google Places landmarks were returned within 1–10 km. Continue using resolved coordinates and live web search."
                };
            }

            return new AreaContextInfo
            {
                IsAvailable = true,
                Highlights = highlights,
                PromptSummary = string.Join("\n", highlights.Select(h => $"- {h}"))
                    + "\n(Note: Nearby Google Places establishments indicate amenity and connectivity context only; they do not prove land market prices.)"
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Optional Google Places area context lookup failed; continuing without it.");
            return new AreaContextInfo
            {
                IsAvailable = false,
                PromptSummary = "Optional Google Places surrounding-area context was unavailable. Continue using resolved coordinates and live web search."
            };
        }
    }

    private async Task<List<string>> SearchNearbyAsync(
        double latitude,
        double longitude,
        int radiusMeters,
        string[] includedTypes,
        int maxResultCount,
        CancellationToken cancellationToken)
    {
        var endpoint = $"{_options.PlacesBaseUrl.TrimEnd('/')}/places:searchNearby";
        var payload = new
        {
            includedTypes,
            maxResultCount,
            locationRestriction = new
            {
                circle = new
                {
                    center = new { latitude, longitude },
                    radius = (double)radiusMeters
                }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Goog-Api-Key", _options.PlacesKey);
        request.Headers.Add("X-Goog-FieldMask", "places.displayName,places.primaryTypeDisplayName");

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return [];
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (!doc.RootElement.TryGetProperty("places", out var places) || places.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var names = new List<string>();
        foreach (var place in places.EnumerateArray())
        {
            var name = place.TryGetProperty("displayName", out var dn) && dn.TryGetProperty("text", out var textEl)
                ? textEl.GetString()
                : null;
            if (!string.IsNullOrWhiteSpace(name))
            {
                var trimmed = name.Trim();
                if (!trimmed.Equals("[no name]", StringComparison.OrdinalIgnoreCase) &&
                    !trimmed.Equals("unnamed", StringComparison.OrdinalIgnoreCase) &&
                    !trimmed.Equals("unnamed road", StringComparison.OrdinalIgnoreCase) &&
                    !trimmed.Equals("null", StringComparison.OrdinalIgnoreCase) &&
                    !trimmed.Equals("undefined", StringComparison.OrdinalIgnoreCase) &&
                    !trimmed.Equals("n/a", StringComparison.OrdinalIgnoreCase))
                {
                    names.Add(trimmed);
                }
            }
        }

        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
