using System.Text;
using System.Text.Json;
using Greenart.Api.Configuration;
using Greenart.Api.Contracts.Responses;
using Microsoft.Extensions.Options;

namespace Greenart.Api.Services.Location;

public sealed record LocalityOutcome<T>(
    bool IsSuccess,
    int HttpStatusCode,
    T? Data,
    string? ErrorCode,
    string? ErrorMessage);

public interface ILocalityService
{
    Task<LocalityOutcome<List<LocalitySuggestionDto>>> SearchAsync(string query, CancellationToken cancellationToken = default);
    Task<LocalityOutcome<LocalityDetailsDto>> GetDetailsAsync(string placeId, CancellationToken cancellationToken = default);
    Task<LocalityOutcome<LocalityDetailsDto>> GeocodeAsync(string address, CancellationToken cancellationToken = default);
}

public sealed class LocalityService(
    HttpClient httpClient,
    IOptions<GoogleMapsOptions> options,
    ILogger<LocalityService> logger) : ILocalityService
{
    private readonly GoogleMapsOptions _options = options.Value;

    public async Task<LocalityOutcome<List<LocalitySuggestionDto>>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        var trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length < 2)
        {
            return new(true, StatusCodes.Status200OK, [], null, null);
        }

        if (string.IsNullOrWhiteSpace(_options.PlacesKey))
        {
            return new(false, StatusCodes.Status503ServiceUnavailable, null, "geocoding_unconfigured", "Location search is temporarily unavailable.");
        }

        try
        {
            var region = string.IsNullOrWhiteSpace(_options.DefaultRegion) ? "in" : _options.DefaultRegion.Trim().ToLowerInvariant();
            var url = $"{_options.PlacesBaseUrl.TrimEnd('/')}/places:autocomplete";
            var payload = new
            {
                input = trimmed,
                includedRegionCodes = new[] { region }
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            request.Headers.Add("X-Goog-Api-Key", _options.PlacesKey);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 3, 30)));

            using var response = await httpClient.SendAsync(request, cts.Token);
            var body = await response.Content.ReadAsStringAsync(cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Google Places Autocomplete returned HTTP {StatusCode}", (int)response.StatusCode);
                return new(false, StatusCodes.Status502BadGateway, null, "geocoding_upstream_error", "Location search is temporarily unavailable.");
            }

            return new(true, StatusCodes.Status200OK, ParseAutocompleteResponse(body), null, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(false, StatusCodes.Status504GatewayTimeout, null, "geocoding_timeout", "Location search timed out.");
        }
        catch (Exception ex)
        {
            logger.LogWarning("Google Places Autocomplete failed ({FailureType}).", ex.GetType().Name);
            return new(false, StatusCodes.Status502BadGateway, null, "geocoding_error", "Location search failed.");
        }
    }

    public async Task<LocalityOutcome<LocalityDetailsDto>> GetDetailsAsync(string placeId, CancellationToken cancellationToken = default)
    {
        var trimmed = (placeId ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return new(false, StatusCodes.Status400BadRequest, null, "invalid_place_id", "placeId is required.");
        }

        if (string.IsNullOrWhiteSpace(_options.PlacesKey))
        {
            return new(false, StatusCodes.Status503ServiceUnavailable, null, "geocoding_unconfigured", "Location search is temporarily unavailable.");
        }

        try
        {
            var url = $"{_options.PlacesBaseUrl.TrimEnd('/')}/places/{Uri.EscapeDataString(trimmed)}";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("X-Goog-Api-Key", _options.PlacesKey);
            request.Headers.Add("X-Goog-FieldMask", "id,displayName,formattedAddress,location,addressComponents");

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 3, 30)));

            using var response = await httpClient.SendAsync(request, cts.Token);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new(false, StatusCodes.Status404NotFound, null, "place_not_found", "Place not found.");
            }

            var body = await response.Content.ReadAsStringAsync(cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Google Places Details returned HTTP {StatusCode}", (int)response.StatusCode);
                return new(false, StatusCodes.Status502BadGateway, null, "geocoding_upstream_error", "Could not load place details.");
            }

            var details = ParsePlaceDetailsResponse(body, trimmed);
            if (details is null)
            {
                return new(false, StatusCodes.Status404NotFound, null, "place_not_found", "Selected place did not return coordinates.");
            }

            return new(true, StatusCodes.Status200OK, details, null, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(false, StatusCodes.Status504GatewayTimeout, null, "geocoding_timeout", "Place details request timed out.");
        }
        catch (Exception ex)
        {
            logger.LogWarning("Google Places Details failed ({FailureType}).", ex.GetType().Name);
            return new(false, StatusCodes.Status502BadGateway, null, "geocoding_error", "Could not load place details.");
        }
    }

    public async Task<LocalityOutcome<LocalityDetailsDto>> GeocodeAsync(string address, CancellationToken cancellationToken = default)
    {
        var trimmed = (address ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return new(false, StatusCodes.Status400BadRequest, null, "invalid_address", "address is required.");
        }

        if (string.IsNullOrWhiteSpace(_options.GeocodingKey))
        {
            return new(false, StatusCodes.Status503ServiceUnavailable, null, "geocoding_unconfigured", "Location search is temporarily unavailable.");
        }

        try
        {
            var region = string.IsNullOrWhiteSpace(_options.DefaultRegion) ? "in" : _options.DefaultRegion.Trim();
            var url = $"{_options.GeocodingBaseUrl.TrimEnd('?')}?address={Uri.EscapeDataString(trimmed)}&region={Uri.EscapeDataString(region)}&key={Uri.EscapeDataString(_options.GeocodingKey)}";

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 3, 30)));

            using var response = await httpClient.GetAsync(url, cts.Token);
            var body = await response.Content.ReadAsStringAsync(cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Google Forward Geocoding returned HTTP {StatusCode}", (int)response.StatusCode);
                return new(false, StatusCodes.Status502BadGateway, null, "geocoding_upstream_error", "Address geocoding failed.");
            }

            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("status", out var status) &&
                status.GetString() is not ("OK" or "ZERO_RESULTS"))
            {
                var code = status.GetString() == "REQUEST_DENIED" ? "geocoding_denied" : "geocoding_upstream_error";
                logger.LogWarning("Forward geocoding failed with status {Status}", status.GetString());
                return new(false, StatusCodes.Status502BadGateway, null, code, "Address lookup is unavailable.");
            }
            var details = ParseForwardGeocodingResponse(body, trimmed);
            if (details is null)
            {
                return new(false, StatusCodes.Status404NotFound, null, "address_not_found", "No matching location found for address.");
            }

            return new(true, StatusCodes.Status200OK, details, null, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(false, StatusCodes.Status504GatewayTimeout, null, "geocoding_timeout", "Address geocoding timed out.");
        }
        catch (Exception ex)
        {
            logger.LogWarning("Google Forward Geocoding failed ({FailureType}).", ex.GetType().Name);
            return new(false, StatusCodes.Status502BadGateway, null, "geocoding_error", "Address geocoding failed.");
        }
    }

    internal static List<LocalitySuggestionDto> ParseAutocompleteResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("suggestions", out var suggestions) || suggestions.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<LocalitySuggestionDto>();
        foreach (var item in suggestions.EnumerateArray())
        {
            if (!item.TryGetProperty("placePrediction", out var pred) || pred.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var placeId = pred.TryGetProperty("placeId", out var pidEl) ? pidEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(placeId))
            {
                continue;
            }

            var fullText = pred.TryGetProperty("text", out var txtEl) && txtEl.TryGetProperty("text", out var ftEl)
                ? ftEl.GetString() ?? string.Empty
                : string.Empty;

            var mainText = string.Empty;
            var secondaryText = string.Empty;
            if (pred.TryGetProperty("structuredFormat", out var sfEl) && sfEl.ValueKind == JsonValueKind.Object)
            {
                if (sfEl.TryGetProperty("mainText", out var mtEl) && mtEl.TryGetProperty("text", out var mtTxt))
                {
                    mainText = mtTxt.GetString() ?? string.Empty;
                }
                if (sfEl.TryGetProperty("secondaryText", out var stEl) && stEl.TryGetProperty("text", out var stTxt))
                {
                    secondaryText = stTxt.GetString() ?? string.Empty;
                }
            }

            if (string.IsNullOrWhiteSpace(mainText))
            {
                mainText = fullText;
            }

            var types = new List<string>();
            if (pred.TryGetProperty("types", out var typesEl) && typesEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var t in typesEl.EnumerateArray())
                {
                    var s = t.GetString();
                    if (!string.IsNullOrWhiteSpace(s)) types.Add(s);
                }
            }

            list.Add(new LocalitySuggestionDto
            {
                PlaceId = placeId,
                MainText = mainText,
                SecondaryText = secondaryText,
                FullText = string.IsNullOrWhiteSpace(fullText) ? mainText : fullText,
                Types = types
            });
        }

        return list;
    }

    internal static LocalityDetailsDto? ParsePlaceDetailsResponse(string json, string fallbackPlaceId)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("location", out var locEl) ||
            !locEl.TryGetProperty("latitude", out var latEl) || !latEl.TryGetDouble(out var lat) ||
            !locEl.TryGetProperty("longitude", out var lngEl) || !lngEl.TryGetDouble(out var lng))
        {
            return null;
        }

        var placeId = root.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? fallbackPlaceId : fallbackPlaceId;
        var name = root.TryGetProperty("displayName", out var dnEl) && dnEl.TryGetProperty("text", out var dnTxt)
            ? dnTxt.GetString() ?? string.Empty
            : string.Empty;
        var formatted = root.TryGetProperty("formattedAddress", out var faEl) ? faEl.GetString() ?? string.Empty : string.Empty;

        var (locality, district, state, country) = ExtractAddressComponents(root, "addressComponents", "longText");

        return new LocalityDetailsDto
        {
            PlaceId = placeId,
            Name = string.IsNullOrWhiteSpace(name) ? (string.IsNullOrWhiteSpace(locality) ? formatted : locality) : name,
            FormattedAddress = formatted,
            Latitude = lat,
            Longitude = lng,
            Locality = locality ?? name,
            District = district ?? string.Empty,
            State = state ?? string.Empty,
            Country = country ?? string.Empty
        };
    }

    internal static LocalityDetailsDto? ParseForwardGeocodingResponse(string json, string fallbackName)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var results) ||
            results.ValueKind != JsonValueKind.Array ||
            results.GetArrayLength() == 0)
        {
            return null;
        }

        var first = results[0];
        if (!first.TryGetProperty("geometry", out var geom) ||
            !geom.TryGetProperty("location", out var loc) ||
            !loc.TryGetProperty("lat", out var latEl) || !latEl.TryGetDouble(out var lat) ||
            !loc.TryGetProperty("lng", out var lngEl) || !lngEl.TryGetDouble(out var lng))
        {
            return null;
        }

        var placeId = first.TryGetProperty("place_id", out var pidEl) ? pidEl.GetString() ?? string.Empty : string.Empty;
        var formatted = first.TryGetProperty("formatted_address", out var faEl) ? faEl.GetString() ?? string.Empty : string.Empty;
        var (locality, district, state, country) = ExtractAddressComponents(first, "address_components", "long_name");

        return new LocalityDetailsDto
        {
            PlaceId = placeId,
            Name = locality ?? fallbackName,
            FormattedAddress = formatted,
            Latitude = lat,
            Longitude = lng,
            Locality = locality ?? fallbackName,
            District = district ?? string.Empty,
            State = state ?? string.Empty,
            Country = country ?? string.Empty
        };
    }

    private static (string? Locality, string? District, string? State, string? Country) ExtractAddressComponents(
        JsonElement container,
        string arrayProperty,
        string nameProperty)
    {
        string? locality = null;
        string? sublocality = null;
        string? district = null;
        string? state = null;
        string? country = null;

        if (!container.TryGetProperty(arrayProperty, out var components) || components.ValueKind != JsonValueKind.Array)
        {
            return (null, null, null, null);
        }

        foreach (var comp in components.EnumerateArray())
        {
            var text = comp.TryGetProperty(nameProperty, out var nEl) ? nEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(text) || !comp.TryGetProperty("types", out var typesEl) || typesEl.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var types = typesEl.EnumerateArray()
                .Select(t => t.GetString())
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (locality is null && types.Contains("locality")) locality = text;
            else if (sublocality is null && (types.Contains("sublocality_level_1") || types.Contains("sublocality") || types.Contains("administrative_area_level_3"))) sublocality = text;

            if (district is null && types.Contains("administrative_area_level_2")) district = text;
            if (state is null && types.Contains("administrative_area_level_1")) state = text;
            if (country is null && types.Contains("country")) country = text;
        }

        return (locality ?? sublocality, district, state, country);
    }
}
