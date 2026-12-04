namespace Greenart.Api.Configuration;

/// <summary>
/// Loads key=value pairs from the nearest .env file before ASP.NET configuration is built.
/// Existing process environment variables take precedence. Never logs secret values.
/// </summary>
public static class EnvLoader
{
    public static void LoadNearestDotEnv()
    {
        var path = FindDotEnv(Directory.GetCurrentDirectory())
                   ?? FindDotEnv(AppContext.BaseDirectory);
        if (path is null || !File.Exists(path))
        {
            return;
        }

        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith("export ", StringComparison.Ordinal))
            {
                line = line[7..].TrimStart();
            }

            var separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = line[..separatorIndex].Trim();
            if (string.IsNullOrEmpty(key) || Environment.GetEnvironmentVariable(key) is not null)
            {
                continue;
            }

            var value = line[(separatorIndex + 1)..].Trim();
            if (value.Length >= 2 &&
                ((value.StartsWith('"') && value.EndsWith('"')) ||
                 (value.StartsWith('\'') && value.EndsWith('\''))))
            {
                value = value[1..^1];
            }

            // .NET 8 removes environment variables set to an empty string. Preserve explicit Tavily list overrides.
            if (value.Length == 0 && key is "TAVILY_APPROVED_SOURCE_HOSTS" or "TAVILY_DISCOVERY_SOURCE_HOSTS" or "TAVILY_CONTEXT_SOURCE_HOSTS")
                value = " ";

            Environment.SetEnvironmentVariable(key, value);
        }
    }

    private static string? FindDotEnv(string startDirectory)
    {
        var dir = new DirectoryInfo(startDirectory);
        for (var depth = 0; depth < 6 && dir is not null; depth++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
