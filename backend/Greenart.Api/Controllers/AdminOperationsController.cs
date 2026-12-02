using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Models;
using Greenart.Api.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = "AdministratorPolicy")]
public sealed class AdminOperationsController(IAdminOperationsService adminService) : ControllerBase
{
    [HttpGet("dashboard")]
    [ProducesResponseType(typeof(AdminDashboardSummaryResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDashboard(CancellationToken cancellationToken)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await adminService.GetDashboardSummaryAsync(adminId.Value, cancellationToken));
    }

    [HttpGet("users")]
    [ProducesResponseType(typeof(PagedResponse<AdminUserItemDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUsers(
        [FromQuery] string? q = null,
        [FromQuery] AccountStatus? status = null,
        [FromQuery] UserRole? role = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await adminService.GetUsersAsync(adminId.Value, q, status, role, page, pageSize, cancellationToken));
    }

    [HttpPatch("users/{id:guid}/status")]
    [ProducesResponseType(typeof(AdminUserItemDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateUserStatus(
        Guid id,
        [FromBody] UpdateUserStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await adminService.UpdateUserStatusAsync(adminId.Value, id, request, cancellationToken));
    }

    [HttpGet("audit")]
    [ProducesResponseType(typeof(PagedResponse<AdminAuditEntryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAuditLog(
        [FromQuery] string? entityType = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 30,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await adminService.GetAuditLogAsync(adminId.Value, entityType, page, pageSize, cancellationToken));
    }

    private Guid? GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                  User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private IActionResult ToActionResult<T>(AdminServiceResult<T> result) =>
        result.IsSuccess
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new { error = result.ErrorMessage ?? "Admin operation failed." });
}
