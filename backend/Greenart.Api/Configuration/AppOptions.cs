namespace Greenart.Api.Configuration;

public enum SelectedAiProvider
{
    None = 0,
    OpenAI = 1,
    Claude = 2
}

public sealed class AiOptions
{
    public string Provider { get; set; } = string.Empty;
    public bool WebSearchEnabled { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 180;
    public int MaxOutputTokens { get; set; } = 16384;
    public int MaxWebSearches { get; set; } = 5;
    public bool ValuationStorageEnabled { get; set; }
    public int ValuationCacheTtlHours { get; set; } = 720;
    public int ValuationCacheMaxAgeHours { get; set; } = 1440;

    public OpenAiProviderOptions OpenAI { get; set; } = new();
    public AnthropicProviderOptions Anthropic { get; set; } = new();

    public SelectedAiProvider GetSelectedProvider()
    {
        if (string.Equals(Provider?.Trim(), "OpenAI", StringComparison.OrdinalIgnoreCase))
        {
            return SelectedAiProvider.OpenAI;
        }

        if (string.Equals(Provider?.Trim(), "Claude", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Provider?.Trim(), "Anthropic", StringComparison.OrdinalIgnoreCase))
        {
            return SelectedAiProvider.Claude;
        }

        return SelectedAiProvider.None;
    }

    public bool IsUnknownProviderSpecified() =>
        !string.IsNullOrWhiteSpace(Provider) && GetSelectedProvider() == SelectedAiProvider.None;

    /// <summary>
    /// Validates only the currently selected provider's required settings.
    /// Never requires both providers' keys or auto-selects a paid provider.
    /// </summary>
    public (bool IsValid, string? ErrorMessage) ValidateSelectedProvider()
    {
        if (IsUnknownProviderSpecified())
        {
            return (false, $"AI_PROVIDER '{Provider}' is not supported. Supported values: OpenAI, Claude.");
        }

        return GetSelectedProvider() switch
        {
            SelectedAiProvider.None => (false, "AI_PROVIDER is not configured. Set AI_PROVIDER to OpenAI or Claude to enable live valuation."),
            SelectedAiProvider.OpenAI => ValidateOpenAi(),
            SelectedAiProvider.Claude => ValidateAnthropic(),
            _ => (false, "AI provider is not configured.")
        };
    }

    private (bool, string?) ValidateOpenAi()
    {
        if (string.IsNullOrWhiteSpace(OpenAI.ApiKey))
        {
            return (false, "OPENAI_API_KEY is missing for the selected OpenAI provider.");
        }

        if (string.IsNullOrWhiteSpace(OpenAI.Model))
        {
            return (false, "OPENAI_MODEL is missing for the selected OpenAI provider.");
        }

        return (true, null);
    }

    private (bool, string?) ValidateAnthropic()
    {
        if (string.IsNullOrWhiteSpace(Anthropic.ApiKey))
        {
            return (false, "ANTHROPIC_API_KEY is missing for the selected Claude provider.");
        }

        if (string.IsNullOrWhiteSpace(Anthropic.Model))
        {
            return (false, "ANTHROPIC_MODEL is missing for the selected Claude provider.");
        }

        if (WebSearchEnabled && !Anthropic.IsWebSearchToolVersionSupported())
        {
            return (false, "ANTHROPIC_WEB_SEARCH_TOOL_VERSION must be web_search_20250305, web_search_20260209, or web_search_20260318.");
        }

        return (true, null);
    }
}

public sealed class OpenAiProviderOptions
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
}

public sealed class AnthropicProviderOptions
{
    public const string BasicWebSearch = "web_search_20250305";
    public const string FilteredWebSearch = "web_search_20260209";
    public const string FilteredWebSearchWithResponseInclusion = "web_search_20260318";

    public string BaseUrl { get; set; } = "https://api.anthropic.com/v1";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string ReasoningEffort { get; set; } = "medium";
    public string WebSearchToolVersion { get; set; } = BasicWebSearch;

    public bool IsWebSearchToolVersionSupported() =>
        WebSearchToolVersion is BasicWebSearch or FilteredWebSearch or FilteredWebSearchWithResponseInclusion;

    public string GetNormalizedReasoningEffort()
    {
        var normalized = ReasoningEffort?.Trim().ToLowerInvariant();
        return normalized is "low" or "medium" or "high" ? normalized : "medium";
    }
}

public sealed class GoogleMapsOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string? GeocodingApiKey { get; set; }
    public string? PlacesApiKey { get; set; }
    public string GeocodingKey => string.IsNullOrWhiteSpace(GeocodingApiKey) ? ApiKey : GeocodingApiKey;
    public string PlacesKey => string.IsNullOrWhiteSpace(PlacesApiKey) ? ApiKey : PlacesApiKey;
    public string GeocodingBaseUrl { get; set; } = "https://maps.googleapis.com/maps/api/geocode/json";
    public string PlacesBaseUrl { get; set; } = "https://places.googleapis.com/v1";
    public string DefaultRegion { get; set; } = "in";
    public int TimeoutSeconds { get; set; } = 15;
    public int ImmediateRadiusMeters { get; set; } = 1000;
    public int NearbyRadiusMeters { get; set; } = 5000;
    public int MajorRadiusMeters { get; set; } = 10000;
}

public sealed class AuthOptions
{
    public string JwtIssuer { get; set; } = "greenart.group";
    public string JwtAudience { get; set; } = "greenart-clients";
    public string JwtSecretKey { get; set; } = string.Empty;
    public string[] AllowedCorsOrigins { get; set; } = [];
    public string[] GoogleClientIds { get; set; } = [];
}

public static class ConfigurationExtensions
{
    public static AiOptions BindAiOptions(IConfiguration configuration)
    {
        var options = new AiOptions();
        configuration.GetSection("AI").Bind(options);

        options.Provider = EnvOrConfig("AI_PROVIDER", options.Provider);
        options.WebSearchEnabled = EnvBoolOrDefault("AI_WEB_SEARCH_ENABLED", options.WebSearchEnabled);
        options.TimeoutSeconds = EnvIntOrDefault("AI_TIMEOUT_SECONDS", options.TimeoutSeconds, 10, 300);
        options.MaxOutputTokens = EnvIntOrDefault("AI_MAX_OUTPUT_TOKENS", options.MaxOutputTokens, 512, 32768);
        options.MaxWebSearches = EnvIntOrDefault("AI_MAX_WEB_SEARCHES", options.MaxWebSearches, 1, 20);
        options.ValuationStorageEnabled = EnvBoolOrDefault("VALUATION_STORAGE_ENABLED", options.ValuationStorageEnabled);
        options.ValuationCacheTtlHours = EnvIntOrDefault("VALUATION_CACHE_TTL_HOURS", options.ValuationCacheTtlHours, 1, 2160);
        options.ValuationCacheMaxAgeHours = EnvIntOrDefault("VALUATION_CACHE_MAX_AGE_HOURS", options.ValuationCacheMaxAgeHours, 1, 8760);

        options.OpenAI.ApiKey = EnvOrConfig("OPENAI_API_KEY", options.OpenAI.ApiKey);
        options.OpenAI.Model = EnvOrConfig("OPENAI_MODEL", options.OpenAI.Model);
        options.OpenAI.BaseUrl = EnvOrConfig("OPENAI_BASE_URL", options.OpenAI.BaseUrl).TrimEnd('/');

        options.Anthropic.ApiKey = EnvOrConfig("ANTHROPIC_API_KEY", options.Anthropic.ApiKey);
        options.Anthropic.Model = EnvOrConfig("ANTHROPIC_MODEL", options.Anthropic.Model);
        options.Anthropic.BaseUrl = EnvOrConfig("ANTHROPIC_BASE_URL", options.Anthropic.BaseUrl).TrimEnd('/');
        options.Anthropic.WebSearchToolVersion = EnvOrConfig("ANTHROPIC_WEB_SEARCH_TOOL_VERSION", options.Anthropic.WebSearchToolVersion);
        options.Anthropic.ReasoningEffort = EnvOrConfig("AI_REASONING_EFFORT", options.Anthropic.ReasoningEffort);

        return options;
    }

    public static LandResearchOptions BindLandResearchOptions(IConfiguration configuration)
    {
        var options = new LandResearchOptions();
        configuration.GetSection("LandResearch").Bind(options);
        options.Provider = EnvOrConfig("LAND_RESEARCH_PROVIDER", options.Provider);
        options.IncludeNearbyAmenities = EnvBoolOrDefault("TAVILY_INCLUDE_NEARBY_AMENITIES", options.IncludeNearbyAmenities);
        var tavily = options.Tavily;
        tavily.ApiKey = EnvOrConfig("TAVILY_API_KEY", tavily.ApiKey);
        tavily.ApprovedSourceHosts = BindHosts("TAVILY_APPROVED_SOURCE_HOSTS", tavily.ApprovedSourceHosts);
        tavily.DiscoverySourceHosts = BindHosts("TAVILY_DISCOVERY_SOURCE_HOSTS", tavily.DiscoverySourceHosts);
        tavily.ContextSourceHosts = BindHosts("TAVILY_CONTEXT_SOURCE_HOSTS", tavily.ContextSourceHosts);
        tavily.SearchDepth = EnvOrConfig("TAVILY_SEARCH_DEPTH", tavily.SearchDepth);
        tavily.ExtractDepth = EnvOrConfig("TAVILY_EXTRACT_DEPTH", tavily.ExtractDepth);
        tavily.MaxSearches = EnvIntOrDefault("TAVILY_MAX_SEARCHES", tavily.MaxSearches, 1, 5);
        tavily.MaxResultsPerSearch = EnvIntOrDefault("TAVILY_MAX_RESULTS_PER_SEARCH", tavily.MaxResultsPerSearch, 1, 5);
        tavily.MaxExtractUrls = EnvIntOrDefault("TAVILY_MAX_EXTRACT_URLS", tavily.MaxExtractUrls, 1, 10);
        tavily.MaxConcurrency = EnvIntOrDefault("TAVILY_MAX_CONCURRENCY", tavily.MaxConcurrency, 1, 3);
        tavily.TimeoutSeconds = EnvIntOrDefault("TAVILY_TIMEOUT_SECONDS", tavily.TimeoutSeconds, 1, 45);
        return options;
    }

    public static GoogleMapsOptions BindGoogleMapsOptions(IConfiguration configuration)
    {
        var options = new GoogleMapsOptions();
        configuration.GetSection("GoogleMaps").Bind(options);

        var mapsKey = Environment.GetEnvironmentVariable("GOOGLE_MAPS_API_KEY");
        var geocodingKey = Environment.GetEnvironmentVariable("GEOCODING_API_KEY");
        options.ApiKey = !string.IsNullOrWhiteSpace(mapsKey) ? mapsKey.Trim() : (geocodingKey?.Trim() ?? options.ApiKey);
        if (!string.IsNullOrWhiteSpace(geocodingKey)) options.GeocodingApiKey = geocodingKey.Trim();
        var placesKey = Environment.GetEnvironmentVariable("GOOGLE_PLACES_API_KEY");
        if (!string.IsNullOrWhiteSpace(placesKey)) options.PlacesApiKey = placesKey.Trim();
        options.DefaultRegion = EnvOrConfig("GEOCODING_DEFAULT_REGION", options.DefaultRegion);
        options.PlacesBaseUrl = EnvOrConfig("GEOCODING_API_BASE_URL", options.PlacesBaseUrl).TrimEnd('/');
        return options;
    }

    public static AuthOptions BindAuthOptions(IConfiguration configuration)
    {
        var originsRaw = EnvOrConfig("ALLOWED_CORS_ORIGINS", "http://localhost:5173,http://localhost:3000");
        var origins = originsRaw
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var googleClientsRaw = EnvOrConfig("GOOGLE_OAUTH_CLIENT_IDS", EnvOrConfig("GOOGLE_CLIENT_ID", string.Empty));
        var googleClients = googleClientsRaw
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return new AuthOptions
        {
            JwtIssuer = EnvOrConfig("JWT_ISSUER", "greenart.group"),
            JwtAudience = EnvOrConfig("JWT_AUDIENCE", "greenart-clients"),
            JwtSecretKey = EnvOrConfig("JWT_SECRET_KEY", string.Empty),
            AllowedCorsOrigins = origins,
            GoogleClientIds = googleClients
        };
    }

    public static string? BuildPostgresConnectionString(IConfiguration configuration)
    {
        var databaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
        if (!string.IsNullOrWhiteSpace(databaseUrl))
        {
            return ConvertPostgresUriToConnectionString(databaseUrl.Trim());
        }

        var fromConfig = configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(fromConfig))
        {
            return fromConfig;
        }

        var host = Environment.GetEnvironmentVariable("DB_HOST");
        var dbName = Environment.GetEnvironmentVariable("DB_NAME");
        var user = Environment.GetEnvironmentVariable("DB_USER");
        var password = Environment.GetEnvironmentVariable("DB_PASSWORD");
        var portRaw = Environment.GetEnvironmentVariable("DB_PORT");

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(dbName) || string.IsNullOrWhiteSpace(user))
        {
            return null;
        }

        var port = int.TryParse(portRaw, out var parsedPort) && parsedPort > 0 ? parsedPort : 5432;
        return $"Host={host.Trim()};Port={port};Database={dbName.Trim()};Username={user.Trim()};Password={password ?? string.Empty};";
    }

    private static string ConvertPostgresUriToConnectionString(string uriString)
    {
        if (!uriString.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !uriString.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return uriString;
        }

        var uri = new Uri(uriString);
        var userInfo = uri.UserInfo.Split(':', 2);
        var username = Uri.UnescapeDataString(userInfo[0]);
        var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty;
        var database = uri.AbsolutePath.TrimStart('/');
        var port = uri.Port > 0 ? uri.Port : 5432;
        var sslPart = uri.Query.Contains("sslmode=require", StringComparison.OrdinalIgnoreCase)
            ? "SSL Mode=Require;Trust Server Certificate=true;"
            : string.Empty;

        return $"Host={uri.Host};Port={port};Database={database};Username={username};Password={password};{sslPart}";
    }

    private static string[] BindHosts(string key, string[] defaults) =>
        (Environment.GetEnvironmentVariable(key) ?? string.Join(',', defaults))
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(host => host.ToLowerInvariant()).Distinct().ToArray();

    private static string EnvOrConfig(string envKey, string fallback)
    {
        var val = Environment.GetEnvironmentVariable(envKey);
        return string.IsNullOrWhiteSpace(val) ? fallback : val.Trim();
    }

    private static bool EnvBoolOrDefault(string envKey, bool fallback)
    {
        var val = Environment.GetEnvironmentVariable(envKey);
        return bool.TryParse(val, out var parsed) ? parsed : fallback;
    }

    private static int EnvIntOrDefault(string envKey, int fallback, int min, int max)
    {
        var val = Environment.GetEnvironmentVariable(envKey);
        return int.TryParse(val, out var parsed) ? Math.Clamp(parsed, min, max) : fallback;
    }
}
