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

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            fallback.Limitation = "Google Maps API key is not configured.";
            return fallback;
        }

        try
        {
            var latStr = latitude.ToString("G17", CultureInfo.InvariantCulture);
            var lngStr = longitude.ToString("G17", CultureInfo.InvariantCulture);
            var region = string.IsNullOrWhiteSpace(_options.DefaultRegion) ? "in" : _options.DefaultRegion;
            var url = $"{_options.GeocodingBaseUrl.TrimEnd('?')}?latlng={latStr},{lngStr}&region={Uri.EscapeDataString(region)}&key={Uri.EscapeDataString(_options.ApiKey)}";

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 3, 60)));

            using var response = await httpClient.GetAsync(url, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Google Reverse Geocoding returned HTTP {StatusCode}", (int)response.StatusCode);
                fallback.Limitation = $"Google Reverse Geocoding failed with HTTP {(int)response.StatusCode}.";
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
                fallback.Limitation = $"Google Reverse Geocoding returned status '{status ?? "Unknown"}'.";
                return fallback;
            }

            if (!doc.RootElement.TryGetProperty("results", out var results) ||
                results.ValueKind != JsonValueKind.Array ||
                results.GetArrayLength() == 0)
            {
                fallback.Limitation = "Google Reverse Geocoding returned no address results.";
                return fallback;
            }

            return ParseGeocodingResults(latitude, longitude, results, hint);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Google Reverse Geocoding timed out.");
            fallback.Limitation = "Google Reverse Geocoding timed out.";
            return fallback;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Google Reverse Geocoding failed unexpectedly.");
            fallback.Limitation = "Google Reverse Geocoding failed.";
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
        string? taluk = null;
        string? district = null;
        string? state = null;
        string? country = null;
        string? postalCode = null;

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

        return new ResolvedLocation
        {
            Latitude = latitude,
            Longitude = longitude,
            FormattedAddress = formattedAddress,
            Locality = locality ?? sublocality ?? NullIfBlank(hint?.Locality),
            Taluk = taluk ?? NullIfBlank(hint?.Taluk),
            District = district ?? NullIfBlank(hint?.District),
            State = state ?? NullIfBlank(hint?.State),
            Country = country,
            PostalCode = postalCode,
            IsResolved = true
        };
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
