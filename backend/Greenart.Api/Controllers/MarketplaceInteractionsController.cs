using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Models;
using Greenart.Api.Services.Marketplace;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Greenart.Api.Controllers;

[ApiController]
public sealed class MarketplaceInteractionsController(IMarketplaceInteractionService interactionService) : ControllerBase
{
    [HttpPost("/api/v1/properties/{id:guid}/favourite")]
    [Authorize(Policy = "CustomerPolicy")]
    public async Task<IActionResult> AddFavourite(Guid id, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await interactionService.AddFavouriteAsync(userId.Value, id, cancellationToken));
    }

    [HttpDelete("/api/v1/properties/{id:guid}/favourite")]
    [Authorize(Policy = "CustomerPolicy")]
    public async Task<IActionResult> RemoveFavourite(Guid id, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await interactionService.RemoveFavouriteAsync(userId.Value, id, cancellationToken));
    }

    [HttpGet("/api/v1/users/me/favourites")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(List<FavouriteListingDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyFavourites(CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await interactionService.GetMyFavouritesAsync(userId.Value, cancellationToken));
    }

    [HttpPost("/api/v1/properties/{id:guid}/enquiries")]
    [Authorize(Policy = "CustomerPolicy")]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(EnquiryDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateEnquiry(
        Guid id,
        [FromBody] CreateEnquiryRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await interactionService.CreateEnquiryAsync(userId.Value, id, request, cancellationToken));
    }

    [HttpGet("/api/v1/users/me/enquiries")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(List<EnquiryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBuyerEnquiries(CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await interactionService.GetBuyerEnquiriesAsync(userId.Value, cancellationToken));
    }

    [HttpGet("/api/v1/sellers/me/enquiries")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(List<EnquiryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSellerEnquiries(
        [FromQuery] Guid? listingId = null,
        [FromQuery] EnquiryStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await interactionService.GetSellerEnquiriesAsync(userId.Value, listingId, status, cancellationToken));
    }

    [HttpPatch("/api/v1/sellers/me/enquiries/{id:guid}")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(EnquiryDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateSellerEnquiryStatus(
        Guid id,
        [FromBody] UpdateEnquiryStatusRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await interactionService.UpdateSellerEnquiryStatusAsync(userId.Value, id, request, cancellationToken));
    }

    [HttpGet("/api/v1/admin/properties/enquiries")]
    [Authorize(Policy = "AdministratorPolicy")]
    [ProducesResponseType(typeof(AdminEnquiryQueueResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAdminEnquiries(
        [FromQuery] EnquiryStatus? status = null,
        [FromQuery] Guid? listingId = null,
        [FromQuery] Guid? sellerId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await interactionService.GetAdminEnquiriesAsync(
            adminId.Value, status, listingId, sellerId, page, pageSize, cancellationToken));
    }

    [HttpPatch("/api/v1/admin/properties/enquiries/{id:guid}")]
    [Authorize(Policy = "AdministratorPolicy")]
    [ProducesResponseType(typeof(EnquiryDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateAdminEnquiryStatus(
        Guid id,
        [FromBody] UpdateEnquiryStatusRequest request,
        CancellationToken cancellationToken)
    {
        var adminId = GetCurrentUserId();
        if (adminId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await interactionService.UpdateAdminEnquiryStatusAsync(adminId.Value, id, request, cancellationToken));
    }

    private Guid? GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                  User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private IActionResult ToActionResult<T>(InteractionServiceResult<T> result) =>
        result.IsSuccess
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new { error = result.ErrorMessage ?? "Marketplace interaction failed." });
}
