using System.Globalization;
using Greenart.Api.Models;

namespace Greenart.Api.Services.Valuation;

public interface IValuationPromptService
{
    string BuildPrompt(ResolvedLocation location, AreaContextInfo areaContext, string researchDate);
}

public sealed class ValuationPromptService : IValuationPromptService
{
    private readonly string _template;

    public ValuationPromptService(IHostEnvironment environment)
    {
        var candidates = new[]
        {
            Path.Combine(environment.ContentRootPath, "Prompts", "LandValuationPrompt.txt"),
            Path.Combine(AppContext.BaseDirectory, "Prompts", "LandValuationPrompt.txt")
        };

        var promptPath = candidates.FirstOrDefault(File.Exists)
                         ?? throw new FileNotFoundException("Master prompt file Prompts/LandValuationPrompt.txt was not found.");

        _template = File.ReadAllText(promptPath);
    }

    public ValuationPromptService(string template)
    {
        _template = template;
    }

    public string BuildPrompt(ResolvedLocation location, AreaContextInfo areaContext, string researchDate)
    {
        return _template
            .Replace("{{LOCALITY}}", DisplayOrUnknown(location.Locality), StringComparison.Ordinal)
            .Replace("{{TALUK}}", DisplayOrUnknown(location.Taluk), StringComparison.Ordinal)
            .Replace("{{DISTRICT}}", DisplayOrUnknown(location.District), StringComparison.Ordinal)
            .Replace("{{STATE}}", DisplayOrUnknown(location.State), StringComparison.Ordinal)
            .Replace("{{LATITUDE}}", location.Latitude.ToString("F6", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{{LONGITUDE}}", location.Longitude.ToString("F6", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{{RESEARCH_DATE}}", researchDate, StringComparison.Ordinal)
            .Replace("{{AREA_CONTEXT}}", areaContext.PromptSummary, StringComparison.Ordinal);
    }

    private static string DisplayOrUnknown(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "Unknown" : value.Trim();
}
