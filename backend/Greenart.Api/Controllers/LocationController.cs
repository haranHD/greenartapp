using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Services.Location;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1/location")]
public sealed class LocationController(ILocationService locationService) : ControllerBase
{
    [HttpPost("resolve")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(LocationResolveResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<LocationResolveResponse>> Resolve(
        [FromBody] LocationResolveRequest request,
        CancellationToken cancellationToken)
    {
        var resolved = await locationService.ResolveAsync(
            request.Latitude,
            request.Longitude,
            null,
            cancellationToken);

        return Ok(new LocationResolveResponse
        {
            Latitude = resolved.Latitude,
            Longitude = resolved.Longitude,
            FormattedAddress = resolved.FormattedAddress,
            Locality = resolved.Locality,
            Taluk = resolved.Taluk,
            District = resolved.District,
            State = resolved.State,
            Country = resolved.Country,
            PostalCode = resolved.PostalCode,
            ResolutionStatus = resolved.IsResolved ? "Resolved" : "Unavailable",
            Limitation = resolved.Limitation
        });
    }
}
