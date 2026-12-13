using Greenart.Api.Data;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Services.Sellers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1/sellers")]
[Authorize(Policy = "CustomerPolicy")]
public sealed class SellersController(ISellerService sellerService) : ControllerBase
{
    public sealed record PushSubscription(string Token, bool Enabled);

    [HttpPut("me/push")]
    [EnableRateLimiting("AuthRateLimit")]
    public async Task<IActionResult> Subscribe([FromBody] PushSubscription request,
        [FromServices] GreenartDbContext db, CancellationToken ct)
    {
        var owner = GetCurrentUserId();
        if (owner is null) return Unauthorized();
        if (!SellerPushWorker.ValidToken(request.Token)) return BadRequest();
        if (!request.Enabled)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM seller_push WHERE token = {request.Token} AND user_id = {owner.Value}", ct);
            return NoContent();
        }

        var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO seller_push(token, user_id, application_id, version)
            SELECT {request.Token}, user_id, id, version FROM seller_applications
            WHERE user_id = {owner.Value} AND status = 'PendingReview'
            ON CONFLICT(token) DO UPDATE SET user_id = excluded.user_id,
                application_id = excluded.application_id, version = excluded.version,
                next_attempt = now(), expires_at = excluded.expires_at, attempts = 0, ticket = NULL, lease = NULL
            """, ct);
        return count > 0 ? NoContent() : Conflict();
    }

    [HttpGet("me")]
    [ProducesResponseType(typeof(SellerStatusDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await sellerService.GetMyStatusAsync(userId.Value, cancellationToken));
    }

    [HttpPost("apply")]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(SellerStatusDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> Apply(
        [FromBody] SellerApplicationRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await sellerService.ApplyAsync(userId.Value, request, cancellationToken));
    }

    [HttpPatch("me/application")]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(SellerStatusDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Correct(
        [FromBody] SellerApplicationRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await sellerService.CorrectAsync(userId.Value, request, cancellationToken));
    }

    private Guid? GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                  User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private IActionResult ToActionResult<T>(SellerServiceResult<T> result) =>
        result.IsSuccess
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new { error = result.ErrorMessage ?? "Seller request failed." });
}
