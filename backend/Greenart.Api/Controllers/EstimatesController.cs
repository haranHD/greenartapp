using System.Security.Claims;
using Greenart.Api.Contracts.Requests;
using Npgsql;
using Microsoft.EntityFrameworkCore;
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
    ValuationUsageService usage,
    IAuthorizationService authorization) : ControllerBase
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

        request.Refresh = false;
        var administrator = (await authorization.AuthorizeAsync(User, "AdministratorPolicy")).Succeeded;
        request.IncludeDiagnostics &= administrator;
        if (administrator) return Format(await valuationService.EstimateAreaMarketAsync(request, cancellationToken), true);
        if (!TryGetUser(out var user)) return Unauthorized();
        if (request.IdempotencyKey is not { } key || key == Guid.Empty)
            return BadRequest(new { code = "ValuationRequestIdRequired", error = "Start the check again with the updated app." });

        ValuationReservation? reservation = null;
        try
        {
            reservation = await usage.ReserveAsync(user, request, cancellationToken);
            if (reservation.Error is { } error)
            {
                if (error == "DailyValuationLimit") return StatusCode(429, new { code = error, usage = await usage.GetUsageAsync(user, cancellationToken) });
                return Conflict(new { code = error });
            }
            if (reservation.Replay)
            {
                var saved = await usage.ReplayAsync(user, reservation, request, cancellationToken);
                return saved is null ? Conflict(new { code = "ValuationAlreadyDelivered" }) : Ok(saved);
            }

            var outcome = await valuationService.EstimateAreaMarketAsync(request, cancellationToken);
            if (outcome.Response is { } customerResponse) customerResponse.Diagnostics = null;
            cancellationToken.ThrowIfCancellationRequested();
            if (!await usage.FinishAsync(user, reservation, outcome, CancellationToken.None))
                return Conflict(new { code = "ValuationRequestExpired" });
            reservation = null;
            return Format(outcome, false);
        }
        catch (Exception exception) when (exception is NpgsqlException or DbUpdateException or TimeoutException)
        {
            return StatusCode(503, new { code = "ValuationUsageUnavailable" });
        }
        finally
        {
            if (reservation?.LeaseId is not null)
            {
                try { await usage.FinishAsync(user, reservation, null, CancellationToken.None); }
                catch (Exception exception) when (exception is NpgsqlException or DbUpdateException or TimeoutException)
                {
                    // The reservation expires even if PostgreSQL is temporarily unreachable.
                }
            }
        }
    }

    [HttpGet("usage")]
    [Authorize(Policy = "ValuationAccessPolicy")]
    public async Task<IActionResult> GetUsage(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (!TryGetUser(out var user)) return Unauthorized();
        return Ok(await usage.GetUsageAsync(user, ct));
    }

    private bool TryGetUser(out Guid user) => Guid.TryParse(
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out user);

    private IActionResult Format(ValuationExecutionOutcome outcome, bool administrator)
    {
        if (outcome.IsSuccess && outcome.Response is { } result)
        {
            if (!administrator) result.Diagnostics = null;
            return Ok(result);
        }
        return StatusCode(outcome.HttpStatusCode, new
        {
            error = "Land market valuation could not be completed.",
            code = outcome.ErrorCode ?? "ValuationFailed",
            diagnostics = administrator ? outcome.Diagnostics : null
        });
    }
}
