using Greenart.Api.Contracts.Responses;
using Greenart.Api.Services.Location;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1/localities")]
[AllowAnonymous]
public sealed class LocalitiesController(ILocalityService localityService) : ControllerBase
{
    [HttpGet("search")]
    [ProducesResponseType(typeof(List<LocalitySuggestionDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] string q = "", CancellationToken cancellationToken = default)
    {
        var outcome = await localityService.SearchAsync(q, cancellationToken);
        return outcome.IsSuccess
            ? Ok(outcome.Data)
            : StatusCode(outcome.HttpStatusCode, new { error = outcome.ErrorMessage, code = outcome.ErrorCode });
    }

    [HttpGet("details")]
    [ProducesResponseType(typeof(LocalityDetailsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Details([FromQuery] string placeId = "", CancellationToken cancellationToken = default)
    {
        var outcome = await localityService.GetDetailsAsync(placeId, cancellationToken);
        return outcome.IsSuccess
            ? Ok(outcome.Data)
            : StatusCode(outcome.HttpStatusCode, new { error = outcome.ErrorMessage, code = outcome.ErrorCode });
    }

    [HttpGet("geocode")]
    [ProducesResponseType(typeof(LocalityDetailsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Geocode([FromQuery] string address = "", CancellationToken cancellationToken = default)
    {
        var outcome = await localityService.GeocodeAsync(address, cancellationToken);
        return outcome.IsSuccess
            ? Ok(outcome.Data)
            : StatusCode(outcome.HttpStatusCode, new { error = outcome.ErrorMessage, code = outcome.ErrorCode });
    }

    [HttpGet("/api/v1/reference/localities")]
    public IActionResult GetReferenceLocalities() => Ok(Array.Empty<object>());

    [HttpGet("/api/v1/land-records")]
    [HttpGet("/api/v1/land-records/nearby")]
    public IActionResult GetLandRecords() => Ok(Array.Empty<object>());
}
