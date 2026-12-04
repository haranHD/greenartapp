using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Services.Valuation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1/estimates")]
public sealed class EstimatesController(
    IValuationService valuationService,
    IHostEnvironment environment) : ControllerBase
{
    [HttpPost("area-market")]
    [EnableRateLimiting("EstimatesRateLimit")]
    [Authorize(Policy = "ValuationAccessPolicy")]
    [ProducesResponseType(typeof(AreaMarketEstimateResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> EstimateAreaMarket(
        [FromBody] AreaMarketEstimateRequest request,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        var outcome = await valuationService.EstimateAreaMarketAsync(request, cancellationToken);
        if (outcome.IsSuccess && outcome.Response is not null)
        {
            return Ok(outcome.Response);
        }

        return StatusCode(outcome.HttpStatusCode, new
        {
            error = outcome.ErrorMessage ?? "Area valuation could not be completed.",
            code = outcome.ErrorCode ?? "ValuationFailed",
            environment = environment.EnvironmentName,
            diagnostics = outcome.Diagnostics
        });
    }
}
