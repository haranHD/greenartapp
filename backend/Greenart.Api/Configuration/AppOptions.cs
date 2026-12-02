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
    public int TimeoutSeconds { get; set; } = 120;
    public int MaxOutputTokens { get; set; } = 8192;
    public int MaxWebSearches { get; set; } = 5;
    public bool ValuationStorageEnabled { get; set; } = false;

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
    public string BaseUrl { get; set; } = "https://api.anthropic.com/v1";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
}

public sealed class GoogleMapsOptions
{
    public string ApiKey { get; set; } = string.Empty;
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
    public string AdminApiKey { get; set; } = string.Empty;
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

        options.OpenAI.ApiKey = EnvOrConfig("OPENAI_API_KEY", options.OpenAI.ApiKey);
        options.OpenAI.Model = EnvOrConfig("OPENAI_MODEL", options.OpenAI.Model);
        options.OpenAI.BaseUrl = EnvOrConfig("OPENAI_BASE_URL", options.OpenAI.BaseUrl).TrimEnd('/');

        options.Anthropic.ApiKey = EnvOrConfig("ANTHROPIC_API_KEY", options.Anthropic.ApiKey);
        options.Anthropic.Model = EnvOrConfig("ANTHROPIC_MODEL", options.Anthropic.Model);
        options.Anthropic.BaseUrl = EnvOrConfig("ANTHROPIC_BASE_URL", options.Anthropic.BaseUrl).TrimEnd('/');

        return options;
    }

    public static GoogleMapsOptions BindGoogleMapsOptions(IConfiguration configuration)
    {
        var options = new GoogleMapsOptions();
        configuration.GetSection("GoogleMaps").Bind(options);

        var mapsKey = Environment.GetEnvironmentVariable("GOOGLE_MAPS_API_KEY");
        var geocodingKey = Environment.GetEnvironmentVariable("GEOCODING_API_KEY");
        options.ApiKey = !string.IsNullOrWhiteSpace(mapsKey) ? mapsKey.Trim() : (geocodingKey?.Trim() ?? options.ApiKey);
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
            AdminApiKey = EnvOrConfig("ADMIN_API_KEY", string.Empty),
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
