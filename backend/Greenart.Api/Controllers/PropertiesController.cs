using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Models;
using Greenart.Api.Services.Properties;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Greenart.Api.Controllers;

[ApiController]
public sealed class PropertiesController(IPropertyService propertyService, IAuthorizationService authorization) : ControllerBase
{
    [HttpGet("/api/v1/properties")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PagedResponse<PublicPropertyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Browse(
        [FromQuery] string? q,
        [FromQuery] LandUsage? landUsage,
        [FromQuery] string? district,
        [FromQuery] decimal? minPrice,
        [FromQuery] decimal? maxPrice,
        [FromQuery] decimal? minExtentCent,
        [FromQuery] decimal? maxExtentCent,
        [FromQuery] string? sort,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        return ToActionResult(await propertyService.BrowsePublicAsync(
            q, landUsage, district, minPrice, maxPrice, minExtentCent, maxExtentCent, sort, page, pageSize, cancellationToken));
    }

    [HttpGet("/api/v1/properties/map")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PagedResponse<PublicPropertyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchMap(
        [FromQuery] double latitude,
        [FromQuery] double longitude,
        [FromQuery] double radiusMeters = 25000,
        [FromQuery] LandUsage? landUsage = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        return ToActionResult(await propertyService.SearchMapAsync(
            latitude, longitude, radiusMeters, landUsage, page, pageSize, cancellationToken));
    }

    [HttpGet("/api/v1/properties/{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PublicPropertyDetailDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPublicDetail(Guid id, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return ToActionResult(await propertyService.GetPublicDetailAsync(id, cancellationToken));
    }

    [HttpPost("/api/v1/properties")]
    [Authorize(Policy = "CustomerPolicy")]
    [EnableRateLimiting("AuthRateLimit")]
    [ProducesResponseType(typeof(SellerPropertyDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateDraft(
        [FromBody] PropertyUpsertRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.CreateDraftAsync(userId.Value, request, cancellationToken));
    }

    [HttpPatch("/api/v1/properties/{id:guid}")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(SellerPropertyDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateListing(
        Guid id,
        [FromBody] PropertyUpsertRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.UpdateListingAsync(userId.Value, id, request, cancellationToken));
    }

    [HttpPost("/api/v1/properties/{id:guid}/submit")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(SellerPropertyDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Submit(Guid id, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.SubmitForReviewAsync(userId.Value, id, cancellationToken));
    }

    [HttpPost("/api/v1/properties/{id:guid}/media")]
    [Authorize(Policy = "CustomerPolicy")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [ProducesResponseType(typeof(PropertyMediaDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> UploadMedia(
        Guid id,
        IFormFile file,
        [FromForm] ListingMediaKind kind = ListingMediaKind.Photo,
        [FromForm] bool isCover = false,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "A non-empty file is required." });
        }

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, cancellationToken);
        return ToActionResult(await propertyService.UploadMediaAsync(
            userId.Value, id, kind, file.FileName, file.ContentType, ms.ToArray(), isCover, cancellationToken));
    }

    [HttpGet("/api/v1/properties/{id:guid}/media/{mediaId:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> RetrieveMedia(Guid id, Guid mediaId, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        var isAdmin = User.IsInRole("Administrator") &&
            (await authorization.AuthorizeAsync(User, "AdministratorPolicy")).Succeeded;
        var result = await propertyService.GetMediaAsync(userId, isAdmin, id, mediaId, cancellationToken);
        if (!result.IsSuccess || result.Data is null)
        {
            return StatusCode(result.StatusCode, new { error = result.ErrorMessage ?? "Media not found." });
        }

        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return result.Data.ContentType == "application/pdf"
            ? File(result.Data.Content, result.Data.ContentType, "verification-document.pdf")
            : File(result.Data.Content, result.Data.ContentType);
    }

    [HttpPatch("/api/v1/properties/{id:guid}/media")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(List<PropertyMediaDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ReorderMedia(
        Guid id,
        [FromBody] ReorderPropertyMediaRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.ReorderMediaAsync(userId.Value, id, request, cancellationToken));
    }

    [HttpDelete("/api/v1/properties/{id:guid}/media/{mediaId:guid}")]
    [Authorize(Policy = "CustomerPolicy")]
    public async Task<IActionResult> DeleteMedia(Guid id, Guid mediaId, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.DeleteMediaAsync(userId.Value, id, mediaId, cancellationToken));
    }

    [HttpGet("/api/v1/sellers/me/properties")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(PagedResponse<SellerPropertyDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSellerListings(
        [FromQuery] ListingStatus? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.GetSellerListingsAsync(userId.Value, status, page, pageSize, cancellationToken));
    }

    [HttpGet("/api/v1/sellers/me/properties/{id:guid}")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(SellerPropertyDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSellerListingDetail(Guid id, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.GetSellerListingDetailAsync(userId.Value, id, cancellationToken));
    }

    [HttpPatch("/api/v1/sellers/me/properties/{id:guid}/sale-status")]
    [Authorize(Policy = "CustomerPolicy")]
    [ProducesResponseType(typeof(SellerPropertyDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateSaleStatus(
        Guid id,
        [FromBody] UpdateSaleStatusRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized(new { error = "Invalid user identity." });
        return ToActionResult(await propertyService.UpdateSaleStatusAsync(userId.Value, id, request, cancellationToken));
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
            : StatusCode(result.StatusCode, new { error = result.ErrorMessage ?? "Property request failed." });
}
