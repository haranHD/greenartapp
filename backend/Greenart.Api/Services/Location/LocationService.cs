using System.Globalization;
using System.Text.Json;
using Greenart.Api.Configuration;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Models;
using Microsoft.Extensions.Options;

namespace Greenart.Api.Services.Location;

public interface ILocationService
{
    Task<ResolvedLocation> ResolveAsync(
        double latitude,
        double longitude,
        LocationHintDto? hint = null,
        CancellationToken cancellationToken = default);
}

public sealed class LocationService(
    HttpClient httpClient,
    IOptions<GoogleMapsOptions> options,
    ILogger<LocationService> logger) : ILocationService
{
    private readonly GoogleMapsOptions _options = options.Value;

    public async Task<ResolvedLocation> ResolveAsync(
        double latitude,
        double longitude,
        LocationHintDto? hint = null,
        CancellationToken cancellationToken = default)
    {
        var fallback = new ResolvedLocation
        {
            Latitude = latitude,
            Longitude = longitude,
            Locality = NullIfBlank(hint?.Locality),
            Taluk = NullIfBlank(hint?.Taluk),
            District = NullIfBlank(hint?.District),
            State = NullIfBlank(hint?.State),
            IsResolved = false
        };

        if (string.IsNullOrWhiteSpace(_options.GeocodingKey))
        {
            fallback.Limitation = "Location search is temporarily unavailable.";
            return fallback;
        }

        try
        {
            var latStr = latitude.ToString("G17", CultureInfo.InvariantCulture);
            var lngStr = longitude.ToString("G17", CultureInfo.InvariantCulture);
            var region = string.IsNullOrWhiteSpace(_options.DefaultRegion) ? "in" : _options.DefaultRegion;
            var url = $"{_options.GeocodingBaseUrl.TrimEnd('?')}?latlng={latStr},{lngStr}&region={Uri.EscapeDataString(region)}&key={Uri.EscapeDataString(_options.GeocodingKey)}";

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 3, 60)));

            using var response = await httpClient.GetAsync(url, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Google Reverse Geocoding returned HTTP {StatusCode}", (int)response.StatusCode);
                fallback.Limitation = "Location details are temporarily unavailable.";
                return fallback;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cts.Token);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token);

            var status = doc.RootElement.TryGetProperty("status", out var statusEl)
                ? statusEl.GetString()
                : null;

            if (!string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase))
            {
                logger.LogWarning("Google Reverse Geocoding status: {Status}", status ?? "Unknown");
                fallback.Limitation = "Location details could not be found.";
                return fallback;
            }

            if (!doc.RootElement.TryGetProperty("results", out var results) ||
                results.ValueKind != JsonValueKind.Array ||
                results.GetArrayLength() == 0)
            {
                fallback.Limitation = "Location details could not be found.";
                return fallback;
            }

            return ParseGeocodingResults(latitude, longitude, results, hint);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Location search took too long. Try again.");
            fallback.Limitation = "Location search took too long. Try again.";
            return fallback;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Google Reverse Geocoding failed unexpectedly ({FailureType}).", ex.GetType().Name);
            fallback.Limitation = "Location details are temporarily unavailable.";
            return fallback;
        }
    }

    internal static ResolvedLocation ParseGeocodingResults(
        double latitude,
        double longitude,
        JsonElement results,
        LocationHintDto? hint = null)
    {
        var first = results[0];
        var formattedAddress = first.TryGetProperty("formatted_address", out var fmtEl)
            ? NullIfBlank(fmtEl.GetString())
            : null;

        string? locality = null;
        string? sublocality = null;
        string? townOrMunicipality = null;
        string? taluk = null;
        string? district = null;
        string? state = null;
        string? country = null;
        string? postalCode = null;
        var nearbyLocalities = new List<string>();
        var seenNearby = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var result in results.EnumerateArray())
        {
            if (!result.TryGetProperty("address_components", out var components) ||
                components.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var component in components.EnumerateArray())
            {
                var longName = component.TryGetProperty("long_name", out var nameEl)
                    ? NullIfBlank(nameEl.GetString())
                    : null;
                if (longName is null || !component.TryGetProperty("types", out var typesEl))
                {
                    continue;
                }

                var types = typesEl.EnumerateArray()
                    .Select(t => t.GetString())
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                if (locality is null && types.Contains("locality"))
                {
                    locality = longName;
                }
                else if (sublocality is null && (types.Contains("sublocality_level_1") || types.Contains("sublocality") || types.Contains("administrative_area_level_4")))
                {
                    sublocality = longName;
                }

                if (townOrMunicipality is null && (types.Contains("locality") || types.Contains("administrative_area_level_3")))
                {
                    townOrMunicipality = longName;
                }

                if ((types.Contains("sublocality_level_1") || types.Contains("neighborhood") || types.Contains("locality")) &&
                    seenNearby.Add(longName))
                {
                    nearbyLocalities.Add(longName);
                }

                if (taluk is null && types.Contains("administrative_area_level_3"))
                {
                    taluk = longName;
                }

                if (district is null && types.Contains("administrative_area_level_2"))
                {
                    district = longName;
                }

                if (state is null && types.Contains("administrative_area_level_1"))
                {
                    state = longName;
                }

                if (country is null && types.Contains("country"))
                {
                    country = longName;
                }

                if (postalCode is null && types.Contains("postal_code"))
                {
                    postalCode = longName;
                }
            }
        }

        var resolvedLocality = sublocality ?? locality ?? NullIfBlank(hint?.Locality);
        var resolvedTown = townOrMunicipality ?? locality ?? taluk;
        if (string.Equals(resolvedTown, resolvedLocality, StringComparison.OrdinalIgnoreCase))
        {
            resolvedTown = taluk;
        }

        return new ResolvedLocation
        {
            Latitude = latitude,
            Longitude = longitude,
            FormattedAddress = formattedAddress,
            Locality = resolvedLocality,
            TownOrMunicipality = resolvedTown,
            Taluk = taluk ?? NullIfBlank(hint?.Taluk),
            District = district ?? NullIfBlank(hint?.District),
            State = state ?? NullIfBlank(hint?.State),
            Country = country,
            PostalCode = postalCode,
            NearbyLocalities = nearbyLocalities
                .Where(n => !string.Equals(n, resolvedLocality, StringComparison.OrdinalIgnoreCase))
                .Take(4)
                .ToList(),
            IsResolved = true,
            IsCanonicalForValuationCache = (sublocality ?? locality) is not null && district is not null &&
                state is not null && (taluk is not null || NullIfBlank(hint?.Taluk) is null)
        };
    }

    private static string? NullIfBlank(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Equals("[no name]", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("unnamed road", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("unnamed", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("null", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("undefined", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("n/a", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return trimmed;
    }
}
