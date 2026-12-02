using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Models;
using Greenart.Api.Services.Sellers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1/admin/sellers")]
[Authorize(Policy = "AdministratorPolicy")]
public sealed class AdminSellersController(ISellerService sellerService) : ControllerBase
{
    [HttpGet("applications")]
    [ProducesResponseType(typeof(SellerApplicationQueueResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetQueue(
        [FromQuery] SellerStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await sellerService.GetQueueAsync(adminId.Value, status, page, pageSize, cancellationToken));
    }

    [HttpGet("applications/{id:guid}")]
    [ProducesResponseType(typeof(SellerApplicationDetailResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetApplication(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await sellerService.GetApplicationDetailAsync(adminId.Value, id, cancellationToken));
    }

    [HttpPatch("applications/{id:guid}")]
    [ProducesResponseType(typeof(SellerStatusDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Review(
        Guid id,
        [FromBody] ReviewSellerApplicationRequest request,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await sellerService.ReviewAsync(adminId.Value, id, request, cancellationToken));
    }

    [HttpPatch("{id:guid}/suspend")]
    [ProducesResponseType(typeof(SellerStatusDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Suspend(
        Guid id,
        [FromBody] SuspendSellerRequest request,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await sellerService.SuspendAsync(adminId.Value, id, request, cancellationToken));
    }

    [HttpPatch("{id:guid}/reinstate")]
    [ProducesResponseType(typeof(SellerStatusDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Reinstate(
        Guid id,
        [FromBody] SuspendSellerRequest request,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await sellerService.ReinstateAsync(adminId.Value, id, request, cancellationToken));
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
            : StatusCode(result.StatusCode, new { error = result.ErrorMessage ?? "Admin seller request failed." });
}
