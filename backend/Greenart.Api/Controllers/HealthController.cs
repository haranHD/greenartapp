using Greenart.Api.Configuration;
using Greenart.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Greenart.Api.Controllers;

[ApiController]
[AllowAnonymous]
public sealed class HealthController(
    DatabaseHealthService databaseHealthService,
    AiOptions aiOptions,
    LandResearchOptions researchOptions) : ControllerBase
{
    [HttpGet("/health")]
    [HttpGet("/api/v1/health")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHealth(CancellationToken cancellationToken)
    {
        var db = await databaseHealthService.CheckStatusAsync(cancellationToken);
        var (providerValid, providerMessage) = aiOptions.ValidateSelectedProvider();
        var researchError = researchOptions.Validate(aiOptions);
        var selectedProvider = aiOptions.GetSelectedProvider().ToString();

        return Ok(new
        {
            status = "Healthy",
            service = "Greenart.Api",
            utc = DateTime.UtcNow.ToString("O"),
            database = new
            {
                status = db.Status,
                connected = db.Connected
            },
            ai = new
            {
                selectedProvider,
                configured = providerValid && researchError is null,
                landResearchProvider = researchOptions.Provider,
                webSearchEnabled = aiOptions.WebSearchEnabled,
                valuationStorageEnabled = aiOptions.ValuationStorageEnabled,
                statusMessage = providerMessage ?? researchError ?? "Ready"
            }
        });
    }

    [HttpGet("/api/v1")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetApiRoot()
    {
        return Ok(new
        {
            service = "GreenArt Properties API",
            version = "v1",
            endpoints = new[]
            {
                "GET /health",
                "GET /api/v1/health",
                "POST /api/v1/location/resolve",
                "POST /api/v1/estimates/area-market"
            }
        });
    }
}
