using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Models;
using Greenart.Api.Services.Properties;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1/admin/properties")]
[Authorize(Policy = "AdministratorPolicy")]
public sealed class AdminPropertiesController(IPropertyService propertyService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResponse<AdminPropertyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetQueue(
        [FromQuery] ListingStatus? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery, StringLength(120)] string? q = null,
        [FromQuery] ListingSaleStatus? saleStatus = null,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.GetAdminQueueAsync(adminId.Value, status, page, pageSize, cancellationToken, q, saleStatus));
    }

    [HttpGet("pending")]
    [ProducesResponseType(typeof(PagedResponse<AdminPropertyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPending(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.GetAdminQueueAsync(adminId.Value, ListingStatus.PendingReview, page, pageSize, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(AdminPropertyDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDetail(Guid id, CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.GetAdminDetailAsync(adminId.Value, id, cancellationToken));
    }

    [HttpPatch("{id:guid}/moderation")]
    [ProducesResponseType(typeof(AdminPropertyDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Moderate(
        Guid id,
        [FromBody] ModeratePropertyRequest request,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.ModerateAsync(adminId.Value, id, request, cancellationToken));
    }

    private Guid? GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                  User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private IActionResult ToActionResult<T>(PropertyServiceResult<T> result) =>
        result.IsSuccess
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new { error = result.ErrorMessage ?? "Admin property request failed." });
}
