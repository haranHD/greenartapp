using System.Security.Cryptography;
using System.Text;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Npgsql;

namespace Greenart.Api.Services.Properties;

public sealed record PropertyServiceResult<T>(
    bool IsSuccess,
    int StatusCode,
    T? Data,
    string? ErrorMessage)
{
    public static PropertyServiceResult<T> Ok(T data, int statusCode = StatusCodes.Status200OK) =>
        new(true, statusCode, data, null);

    public static PropertyServiceResult<T> Fail(int statusCode, string errorMessage) =>
        new(false, statusCode, default, errorMessage);
}

public sealed record MediaFilePayload(byte[] Content, string ContentType);

public interface IPropertyService
{
    Task<PropertyServiceResult<SellerPropertyDto>> CreateDraftAsync(Guid sellerId, PropertyUpsertRequest request, CancellationToken ct);
    Task<PropertyServiceResult<SellerPropertyDto>> UpdateListingAsync(Guid sellerId, Guid listingId, PropertyUpsertRequest request, CancellationToken ct);
    Task<PropertyServiceResult<SellerPropertyDto>> SubmitForReviewAsync(Guid sellerId, Guid listingId, CancellationToken ct);
    Task<PropertyServiceResult<SellerPropertyDto>> UpdateSaleStatusAsync(Guid sellerId, Guid listingId, UpdateSaleStatusRequest request, CancellationToken ct);
    Task<PropertyServiceResult<PagedResponse<SellerPropertyDto>>> GetSellerListingsAsync(Guid sellerId, ListingStatus? status, int page, int pageSize, CancellationToken ct);
    Task<PropertyServiceResult<SellerPropertyDto>> GetSellerListingDetailAsync(Guid sellerId, Guid listingId, CancellationToken ct);

    Task<PropertyServiceResult<PropertyMediaDto>> UploadMediaAsync(Guid sellerId, Guid listingId, ListingMediaKind kind, string fileName, string contentType, byte[] bytes, bool isCover, CancellationToken ct);
    Task<PropertyServiceResult<MediaFilePayload>> GetMediaAsync(Guid? requesterUserId, bool isAdmin, Guid listingId, Guid mediaId, CancellationToken ct);
    Task<PropertyServiceResult<List<PropertyMediaDto>>> ReorderMediaAsync(Guid sellerId, Guid listingId, ReorderPropertyMediaRequest request, CancellationToken ct);
    Task<PropertyServiceResult<object>> DeleteMediaAsync(Guid sellerId, Guid listingId, Guid mediaId, CancellationToken ct);

    Task<PropertyServiceResult<PagedResponse<PublicPropertyDto>>> BrowsePublicAsync(
        string? query, LandUsage? landUsage, string? district, decimal? minPrice, decimal? maxPrice,
        decimal? minExtentCent, decimal? maxExtentCent, string? sort, int page, int pageSize, CancellationToken ct);
    Task<PropertyServiceResult<PagedResponse<PublicPropertyDto>>> SearchMapAsync(
        double latitude, double longitude, double radiusMeters, LandUsage? landUsage, int page, int pageSize, CancellationToken ct);
    Task<PropertyServiceResult<PublicPropertyDetailDto>> GetPublicDetailAsync(Guid listingId, CancellationToken ct);

    Task<PropertyServiceResult<PagedResponse<AdminPropertyDto>>> GetAdminQueueAsync(Guid adminId, ListingStatus? status, int page, int pageSize, CancellationToken ct, string? search = null, ListingSaleStatus? saleStatus = null);
    Task<PropertyServiceResult<AdminPropertyDto>> GetAdminDetailAsync(Guid adminId, Guid listingId, CancellationToken ct);
    Task<PropertyServiceResult<AdminPropertyDto>> ModerateAsync(Guid adminId, Guid listingId, ModeratePropertyRequest request, CancellationToken ct);
}

public sealed class PublicPropertyDetailDto
{
    public PublicPropertyDto Property { get; set; } = new();
}

public sealed class PropertyService(GreenartDbContext db) : IPropertyService
{
    private const decimal SqFtPerCent = 435.6m;
    private const decimal CentsPerAcre = 100m;
    private const int MaxBytesPerFile = 10 * 1024 * 1024; // 10 MB

    public async Task<PropertyServiceResult<SellerPropertyDto>> CreateDraftAsync(
        Guid sellerId,
        PropertyUpsertRequest request,
        CancellationToken ct)
    {
        var (seller, profile, errorResult) = await EnsureApprovedSellerAsync(sellerId, ct);
        if (errorResult is not null)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(errorResult.StatusCode, errorResult.ErrorMessage!);
        }

        if (request.CreationRequestId.HasValue)
        {
            var existing = await db.MarketplaceListings.AsNoTracking()
                .FirstOrDefaultAsync(l => l.SellerId == sellerId && l.CreationRequestId == request.CreationRequestId.Value, ct);
            if (existing is not null)
            {
                var existingMedia = await LoadMediaAsync(existing.Id, null, ct);
                return PropertyServiceResult<SellerPropertyDto>.Ok(ToSellerDto(existing, existingMedia), StatusCodes.Status200OK);
            }
        }

        var validationError = ValidateUpsertRequest(request);
        if (validationError is not null)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status400BadRequest, validationError);
        }

        var (extentCent, extentSqFt, ratePerCent, ratePerSqFt) = ComputeNormalizedMetrics(
            request.Area, request.AreaUnit, request.AskingPriceTotal);

        var now = DateTime.UtcNow;
        var listing = new MarketplaceListingEntity
        {
            Id = Guid.NewGuid(),
            Title = request.Title.Trim(),
            Description = Clean(request.Description) ?? $"{request.Area} {request.AreaUnit} {request.LandUsage} land in {request.Locality.Trim()}, {request.District.Trim()}.",
            SellerId = sellerId,
            Locality = request.Locality.Trim(),
            Village = Clean(request.Village),
            Taluk = Clean(request.Taluk),
            District = request.District.Trim(),
            State = Clean(request.State) ?? "Tamil Nadu",
            StreetAddress = Clean(request.StreetAddress),
            Landmark = Clean(request.Landmark),
            SurveyNumber = Clean(request.SurveyNumber),
            LandClassification = Clean(request.LandClassification),
            SellerRelationship = Clean(request.SellerRelationship),
            Location = new Point(request.Longitude, request.Latitude) { SRID = 4326 },
            HasExactLocation = true,
            Coordinates = new ListingCoordinates { Latitude = Math.Round(request.Latitude, 6), Longitude = Math.Round(request.Longitude, 6) },
            Features = new ListingFeatures
            {
                RoadAccess = Clean(request.RoadAccess),
                RoadWidthFeet = request.RoadWidthFeet,
                RoadFrontageFeet = request.RoadFrontageFeet,
                WaterAvailable = request.WaterAvailable,
                ElectricityAvailable = request.ElectricityAvailable,
                Fenced = request.Fenced,
                PlotDimensions = Clean(request.PlotDimensions),
                ApprovalDetails = Clean(request.ApprovalDetails)
            },
            LandUsage = request.LandUsage,
            EnteredArea = request.Area,
            EnteredAreaUnit = request.AreaUnit,
            ExtentCent = extentCent,
            ExtentSqFt = extentSqFt,
            OriginalAskingPrice = request.AskingPriceTotal,
            AskingPriceTotal = request.AskingPriceTotal,
            AskingRatePerCent = ratePerCent,
            AskingRatePerSqFt = ratePerSqFt,
            Negotiable = request.Negotiable,
            PricingNotes = Clean(request.PricingNotes),
            ParcelFingerprint = ComputeFingerprint(request),
            CreationRequestId = request.CreationRequestId,
            Version = 1,
            Status = ListingStatus.Draft,
            SaleStatus = ListingSaleStatus.Available,
            ReviewedSellerApplicationId = profile!.CurrentApplicationId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.MarketplaceListings.Add(listing);
        await db.SaveChangesAsync(ct);

        return PropertyServiceResult<SellerPropertyDto>.Ok(ToSellerDto(listing, []), StatusCodes.Status201Created);
    }

    public async Task<PropertyServiceResult<SellerPropertyDto>> UpdateListingAsync(
        Guid sellerId,
        Guid listingId,
        PropertyUpsertRequest request,
        CancellationToken ct)
    {
        var (_, _, errorResult) = await EnsureApprovedSellerAsync(sellerId, ct);
        if (errorResult is not null)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(errorResult.StatusCode, errorResult.ErrorMessage!);
        }

        var listing = await db.MarketplaceListings.FirstOrDefaultAsync(l => l.Id == listingId, ct);
        if (listing is null)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status404NotFound, "Property listing not found.");
        }
        if (listing.SellerId != sellerId)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status403Forbidden, "You do not own this property listing.");
        }
        if (listing.Status is ListingStatus.PendingReview or ListingStatus.Archived or ListingStatus.Suspended or ListingStatus.Sold)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status409Conflict, "This listing cannot be edited in its current status.");
        }
        if (request.Version != listing.Version)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status409Conflict, "Listing has changed. Reload and try again.");
        }

        var validationError = ValidateUpsertRequest(request);
        if (validationError is not null)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status400BadRequest, validationError);
        }

        var (extentCent, extentSqFt, ratePerCent, ratePerSqFt) = ComputeNormalizedMetrics(
            request.Area, request.AreaUnit, request.AskingPriceTotal);

        var now = DateTime.UtcNow;
        var materialChange =
            !string.Equals(listing.Title, request.Title.Trim(), StringComparison.Ordinal) ||
            (Clean(request.Description) is { } description && listing.Description != description) ||
            !string.Equals(listing.District, request.District.Trim(), StringComparison.OrdinalIgnoreCase) ||
            (Clean(request.State) is { } state && !string.Equals(listing.State, state, StringComparison.OrdinalIgnoreCase)) ||
            listing.Village != Clean(request.Village) || listing.Taluk != Clean(request.Taluk) ||
            listing.StreetAddress != Clean(request.StreetAddress) || listing.SurveyNumber != Clean(request.SurveyNumber) ||
            listing.Landmark != Clean(request.Landmark) || listing.LandClassification != Clean(request.LandClassification) ||
            listing.SellerRelationship != Clean(request.SellerRelationship) || listing.Features.ApprovalDetails != Clean(request.ApprovalDetails) ||
            listing.Features.RoadAccess != Clean(request.RoadAccess) || listing.Features.RoadWidthFeet != request.RoadWidthFeet ||
            listing.Features.RoadFrontageFeet != request.RoadFrontageFeet || listing.Features.WaterAvailable != request.WaterAvailable ||
            listing.Features.ElectricityAvailable != request.ElectricityAvailable || listing.Features.Fenced != request.Fenced ||
            listing.Features.PlotDimensions != Clean(request.PlotDimensions) ||
            listing.LandUsage != request.LandUsage ||
            listing.ExtentCent != extentCent ||
            listing.AskingPriceTotal != request.AskingPriceTotal ||
            listing.Negotiable != request.Negotiable || listing.PricingNotes != Clean(request.PricingNotes) ||
            listing.Coordinates.Latitude != Math.Round(request.Latitude, 6) ||
            listing.Coordinates.Longitude != Math.Round(request.Longitude, 6) ||
            !string.Equals(listing.Locality, request.Locality.Trim(), StringComparison.OrdinalIgnoreCase);

        if (listing.AskingPriceTotal != request.AskingPriceTotal)
        {
            db.ListingPriceChanges.Add(new ListingPriceChangeEntity
            {
                Id = Guid.NewGuid(),
                ListingId = listing.Id,
                ChangedByUserId = sellerId,
                PreviousPrice = listing.AskingPriceTotal,
                NewPrice = request.AskingPriceTotal,
                ChangedAtUtc = now
            });
        }

        listing.Title = request.Title.Trim();
        listing.Description = Clean(request.Description) ?? listing.Description;
        listing.Locality = request.Locality.Trim();
        listing.Village = Clean(request.Village);
        listing.Taluk = Clean(request.Taluk);
        listing.District = request.District.Trim();
        listing.State = Clean(request.State) ?? listing.State;
        listing.StreetAddress = Clean(request.StreetAddress);
        listing.Landmark = Clean(request.Landmark);
        listing.SurveyNumber = Clean(request.SurveyNumber);
        listing.LandClassification = Clean(request.LandClassification);
        listing.SellerRelationship = Clean(request.SellerRelationship);
        listing.Location = new Point(request.Longitude, request.Latitude) { SRID = 4326 };
        listing.Coordinates.Latitude = Math.Round(request.Latitude, 6);
        listing.Coordinates.Longitude = Math.Round(request.Longitude, 6);
        listing.Features.RoadAccess = Clean(request.RoadAccess);
        listing.Features.RoadWidthFeet = request.RoadWidthFeet;
        listing.Features.RoadFrontageFeet = request.RoadFrontageFeet;
        listing.Features.WaterAvailable = request.WaterAvailable;
        listing.Features.ElectricityAvailable = request.ElectricityAvailable;
        listing.Features.Fenced = request.Fenced;
        listing.Features.PlotDimensions = Clean(request.PlotDimensions);
        listing.Features.ApprovalDetails = Clean(request.ApprovalDetails);
        listing.LandUsage = request.LandUsage;
        listing.EnteredArea = request.Area;
        listing.EnteredAreaUnit = request.AreaUnit;
        listing.ExtentCent = extentCent;
        listing.ExtentSqFt = extentSqFt;
        listing.AskingPriceTotal = request.AskingPriceTotal;
        listing.AskingRatePerCent = ratePerCent;
        listing.AskingRatePerSqFt = ratePerSqFt;
        listing.Negotiable = request.Negotiable;
        listing.PricingNotes = Clean(request.PricingNotes);
        listing.ParcelFingerprint = ComputeFingerprint(request);
        listing.UpdatedAtUtc = now;
        listing.Version++;

        // Material edits to a published listing require re-review before becoming public again.
        if (listing.Status == ListingStatus.Active && materialChange)
        {
            var prev = listing.Status;
            listing.Status = request.SavePrivately || !await HasSubmissionMediaAsync(listing.Id, ct)
                ? ListingStatus.NeedsChanges
                : ListingStatus.PendingReview;
            listing.PublishedAtUtc = null;
            listing.RejectionReason = listing.Status == ListingStatus.NeedsChanges
                ? "Listing details changed. Submit the property for a new review."
                : null;
            db.ListingModerationChanges.Add(new ListingModerationChangeEntity
            {
                Id = Guid.NewGuid(),
                ListingId = listing.Id,
                ActorUserId = sellerId,
                PreviousStatus = prev,
                NewStatus = listing.Status,
                ListingVersion = listing.Version,
                Reason = "Material changes require re-review.",
                CreatedAtUtc = now
            });
        }

        if (!await SaveListingChangeAsync(ct))
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status409Conflict, "Listing has changed. Reload and try again.");

        var media = await LoadMediaAsync(listing.Id, null, ct);
        return PropertyServiceResult<SellerPropertyDto>.Ok(ToSellerDto(listing, media));
    }

    public async Task<PropertyServiceResult<SellerPropertyDto>> SubmitForReviewAsync(
        Guid sellerId,
        Guid listingId,
        CancellationToken ct)
    {
        var (_, profile, errorResult) = await EnsureApprovedSellerAsync(sellerId, ct);
        if (errorResult is not null)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(errorResult.StatusCode, errorResult.ErrorMessage!);
        }

        var listing = await db.MarketplaceListings.FirstOrDefaultAsync(l => l.Id == listingId, ct);
        if (listing is null)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status404NotFound, "Property listing not found.");
        }
        if (listing.SellerId != sellerId)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status403Forbidden, "You do not own this property listing.");
        }
        if (listing.Status is not (ListingStatus.Draft or ListingStatus.Rejected or ListingStatus.NeedsChanges))
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status409Conflict, "Only draft, rejected, or needs-changes listings can be submitted for review.");
        }

        if (!await HasSubmissionMediaAsync(listing.Id, ct))
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status400BadRequest,
                "Add at least one property photo and one private verification document before submitting.");

        var prev = listing.Status;
        var now = DateTime.UtcNow;
        listing.Status = ListingStatus.PendingReview;
        listing.RejectionReason = null;
        listing.PublishedAtUtc = null;
        listing.ReviewedSellerApplicationId = profile!.CurrentApplicationId;
        listing.UpdatedAtUtc = now;
        listing.Version++;

        db.ListingModerationChanges.Add(new ListingModerationChangeEntity
        {
            Id = Guid.NewGuid(),
            ListingId = listing.Id,
            ActorUserId = sellerId,
            PreviousStatus = prev,
            NewStatus = ListingStatus.PendingReview,
            ListingVersion = listing.Version,
            Reason = "Submitted for administrator review.",
            CreatedAtUtc = now
        });

        if (!await SaveListingChangeAsync(ct))
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status409Conflict, "Listing changed while submitting. Reload and try again.");
        var media = await LoadMediaAsync(listing.Id, null, ct);
        return PropertyServiceResult<SellerPropertyDto>.Ok(ToSellerDto(listing, media));
    }

    public async Task<PropertyServiceResult<SellerPropertyDto>> UpdateSaleStatusAsync(
        Guid sellerId,
        Guid listingId,
        UpdateSaleStatusRequest request,
        CancellationToken ct)
    {
        var listing = await db.MarketplaceListings.FirstOrDefaultAsync(l => l.Id == listingId, ct);
        if (listing is null)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status404NotFound, "Property listing not found.");
        }
        if (listing.SellerId != sellerId)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status403Forbidden, "You do not own this property listing.");
        }
        if (request.Version != listing.Version)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status409Conflict, "Listing has changed. Reload and try again.");
        }

        if (!Enum.IsDefined(request.SaleStatus))
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status400BadRequest, "Unsupported sale status.");
        if (listing.Status == ListingStatus.Suspended && request.SaleStatus != ListingSaleStatus.Archived)
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status409Conflict, "Suspended listings are held for administrator review.");

        var now = DateTime.UtcNow;
        if (request.SaleStatus == ListingSaleStatus.Sold)
        {
            if (listing.Status != ListingStatus.Active)
            {
                return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status409Conflict, "Only an approved listing can be marked as sold.");
            }
            listing.SaleStatus = ListingSaleStatus.Sold;
            listing.Status = ListingStatus.Sold;
        }
        else if (request.SaleStatus == ListingSaleStatus.Unpublished)
        {
            listing.SaleStatus = ListingSaleStatus.Unpublished;
        }
        else if (request.SaleStatus == ListingSaleStatus.Archived)
        {
            listing.SaleStatus = ListingSaleStatus.Archived;
            listing.Status = ListingStatus.Archived;
        }
        else if (request.SaleStatus == ListingSaleStatus.Available)
        {
            var (_, _, errorResult) = await EnsureApprovedSellerAsync(sellerId, ct);
            if (errorResult is not null)
            {
                return PropertyServiceResult<SellerPropertyDto>.Fail(errorResult.StatusCode, errorResult.ErrorMessage!);
            }
            if (listing.Status is ListingStatus.Sold or ListingStatus.Archived)
            {
                return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status409Conflict, "Sold or archived listings cannot be made available directly.");
            }
            listing.SaleStatus = ListingSaleStatus.Available;
        }

        listing.UpdatedAtUtc = now;
        listing.Version++;
        if (!await SaveListingChangeAsync(ct))
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status409Conflict, "Listing has changed. Reload and try again.");

        var media = await LoadMediaAsync(listing.Id, null, ct);
        return PropertyServiceResult<SellerPropertyDto>.Ok(ToSellerDto(listing, media));
    }

    public async Task<PropertyServiceResult<PagedResponse<SellerPropertyDto>>> GetSellerListingsAsync(
        Guid sellerId,
        ListingStatus? status,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = db.MarketplaceListings.AsNoTracking()
            .Where(l => l.SellerId == sellerId && (!status.HasValue || l.Status == status.Value))
            .OrderByDescending(l => l.UpdatedAtUtc);

        var rows = await query.Skip((page - 1) * pageSize).Take(pageSize + 1).ToListAsync(ct);
        var items = new List<SellerPropertyDto>();
        foreach (var row in rows.Take(pageSize))
        {
            var media = await LoadMediaAsync(row.Id, null, ct);
            items.Add(ToSellerDto(row, media));
        }

        return PropertyServiceResult<PagedResponse<SellerPropertyDto>>.Ok(new PagedResponse<SellerPropertyDto>
        {
            Page = page,
            PageSize = pageSize,
            HasMore = rows.Count > pageSize,
            Items = items
        });
    }

    public async Task<PropertyServiceResult<SellerPropertyDto>> GetSellerListingDetailAsync(
        Guid sellerId,
        Guid listingId,
        CancellationToken ct)
    {
        var listing = await db.MarketplaceListings.AsNoTracking().FirstOrDefaultAsync(l => l.Id == listingId, ct);
        if (listing is null)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status404NotFound, "Property listing not found.");
        }
        if (listing.SellerId != sellerId)
        {
            return PropertyServiceResult<SellerPropertyDto>.Fail(StatusCodes.Status403Forbidden, "You do not own this property listing.");
        }

        var media = await LoadMediaAsync(listing.Id, null, ct);
        return PropertyServiceResult<SellerPropertyDto>.Ok(ToSellerDto(listing, media));
    }

    public async Task<PropertyServiceResult<PropertyMediaDto>> UploadMediaAsync(
        Guid sellerId,
        Guid listingId,
        ListingMediaKind kind,
        string fileName,
        string contentType,
        byte[] bytes,
        bool isCover,
        CancellationToken ct)
    {
        var (_, _, errorResult) = await EnsureApprovedSellerAsync(sellerId, ct);
        if (errorResult is not null)
        {
            return PropertyServiceResult<PropertyMediaDto>.Fail(errorResult.StatusCode, errorResult.ErrorMessage!);
        }

        var listing = await db.MarketplaceListings.FirstOrDefaultAsync(l => l.Id == listingId, ct);
        if (listing is null)
        {
            return PropertyServiceResult<PropertyMediaDto>.Fail(StatusCodes.Status404NotFound, "Property listing not found.");
        }
        if (listing.SellerId != sellerId)
        {
            return PropertyServiceResult<PropertyMediaDto>.Fail(StatusCodes.Status403Forbidden, "You do not own this property listing.");
        }

        if (!CanEditListingMedia(listing.Status))
            return PropertyServiceResult<PropertyMediaDto>.Fail(StatusCodes.Status409Conflict, "Attachments cannot be changed in this listing status.");

        if (bytes.Length == 0 || bytes.Length > MaxBytesPerFile)
        {
            return PropertyServiceResult<PropertyMediaDto>.Fail(StatusCodes.Status400BadRequest, "File must be between 1 byte and 10 MB.");
        }

        var validatedContentType = ValidateMagicBytesAndExtension(kind, fileName, contentType, bytes);
        if (validatedContentType is null)
        {
            return PropertyServiceResult<PropertyMediaDto>.Fail(StatusCodes.Status400BadRequest, "Unsupported or invalid file format.");
        }

        var existingMedia = await db.ListingMedia.Where(m => m.ListingId == listingId && m.Kind == kind).ToListAsync(ct);
        if (kind == ListingMediaKind.Photo && existingMedia.Count >= 12)
        {
            return PropertyServiceResult<PropertyMediaDto>.Fail(StatusCodes.Status400BadRequest, "Maximum of 12 photographs per property.");
        }
        if (kind == ListingMediaKind.VerificationDocument && existingMedia.Count >= 10)
        {
            return PropertyServiceResult<PropertyMediaDto>.Fail(StatusCodes.Status400BadRequest, "Maximum of 10 verification documents per property.");
        }

        var makeCover = kind == ListingMediaKind.Photo && (isCover || existingMedia.Count == 0);
        if (makeCover)
        {
            foreach (var m in existingMedia.Where(x => x.IsCover))
            {
                m.IsCover = false;
            }
        }

        var mediaId = Guid.NewGuid();
        var media = new ListingMediaEntity
        {
            Id = mediaId,
            ListingId = listingId,
            Kind = kind,
            ContentType = validatedContentType,
            IsCover = makeCover,
            SortOrder = existingMedia.Count,
            CreatedAtUtc = DateTime.UtcNow
        };
        var blob = new ListingMediaBlobEntity
        {
            MediaId = mediaId,
            Content = bytes
        };

        db.ListingMedia.Add(media);
        db.ListingMediaBlobs.Add(blob);
        RecordMediaChange(listing, sellerId);
        if (!await SaveListingChangeAsync(ct))
            return PropertyServiceResult<PropertyMediaDto>.Fail(StatusCodes.Status409Conflict, "Listing changed while uploading. Reload and try again.");

        return PropertyServiceResult<PropertyMediaDto>.Ok(ToMediaDto(media), StatusCodes.Status201Created);
    }

    public async Task<PropertyServiceResult<MediaFilePayload>> GetMediaAsync(
        Guid? requesterUserId,
        bool isAdmin,
        Guid listingId,
        Guid mediaId,
        CancellationToken ct)
    {
        var media = await db.ListingMedia.AsNoTracking().FirstOrDefaultAsync(m => m.Id == mediaId && m.ListingId == listingId, ct);
        if (media is null)
        {
            return PropertyServiceResult<MediaFilePayload>.Fail(StatusCodes.Status404NotFound, "Media not found.");
        }

        var listing = await db.MarketplaceListings.AsNoTracking().FirstOrDefaultAsync(l => l.Id == listingId, ct);
        if (listing is null)
        {
            return PropertyServiceResult<MediaFilePayload>.Fail(StatusCodes.Status404NotFound, "Listing not found.");
        }

        var isOwner = requesterUserId.HasValue && listing.SellerId == requesterUserId.Value;
        if (media.Kind == ListingMediaKind.VerificationDocument)
        {
            if (!isAdmin && (!isOwner || !await db.Users.AnyAsync(
                user => user.Id == requesterUserId && user.AccountStatus == AccountStatus.Active, ct)))
            {
                return PropertyServiceResult<MediaFilePayload>.Fail(StatusCodes.Status403Forbidden, "Private documents are restricted to the owner and administrators.");
            }
        }
        else if (!isOwner && !isAdmin)
        {
            if (!await PublicEligibleListingsQuery().AnyAsync(row => row.Listing.Id == listing.Id, ct))
            {
                return PropertyServiceResult<MediaFilePayload>.Fail(StatusCodes.Status404NotFound, "Media is not publicly available.");
            }
        }

        var blob = await db.ListingMediaBlobs.AsNoTracking().FirstOrDefaultAsync(b => b.MediaId == mediaId, ct);
        if (blob is null)
        {
            return PropertyServiceResult<MediaFilePayload>.Fail(StatusCodes.Status404NotFound, "Media content missing.");
        }

        return PropertyServiceResult<MediaFilePayload>.Ok(new MediaFilePayload(blob.Content, media.ContentType));
    }

    public async Task<PropertyServiceResult<List<PropertyMediaDto>>> ReorderMediaAsync(
        Guid sellerId,
        Guid listingId,
        ReorderPropertyMediaRequest request,
        CancellationToken ct)
    {
        var listing = await db.MarketplaceListings.FirstOrDefaultAsync(l => l.Id == listingId, ct);
        if (listing is null)
        {
            return PropertyServiceResult<List<PropertyMediaDto>>.Fail(StatusCodes.Status404NotFound, "Property listing not found.");
        }
        if (listing.SellerId != sellerId)
        {
            return PropertyServiceResult<List<PropertyMediaDto>>.Fail(StatusCodes.Status403Forbidden, "You do not own this property listing.");
        }

        if (!CanEditListingMedia(listing.Status))
            return PropertyServiceResult<List<PropertyMediaDto>>.Fail(StatusCodes.Status409Conflict, "Attachments cannot be changed in this listing status.");

        var photos = await db.ListingMedia
            .Where(m => m.ListingId == listingId && m.Kind == ListingMediaKind.Photo)
            .ToListAsync(ct);

        if (request.CoverMediaId.HasValue && photos.Any(p => p.Id == request.CoverMediaId.Value))
        {
            foreach (var p in photos)
            {
                p.IsCover = p.Id == request.CoverMediaId.Value;
            }
        }

        if (request.OrderedPhotoIds is { Count: > 0 })
        {
            for (var i = 0; i < request.OrderedPhotoIds.Count; i++)
            {
                var item = photos.FirstOrDefault(p => p.Id == request.OrderedPhotoIds[i]);
                if (item is not null)
                {
                    item.SortOrder = i;
                }
            }
        }

        RecordMediaChange(listing, sellerId);
        if (!await SaveListingChangeAsync(ct))
            return PropertyServiceResult<List<PropertyMediaDto>>.Fail(StatusCodes.Status409Conflict, "Listing changed while updating media. Reload and try again.");
        var all = await LoadMediaAsync(listingId, null, ct);
        return PropertyServiceResult<List<PropertyMediaDto>>.Ok(all);
    }

    public async Task<PropertyServiceResult<object>> DeleteMediaAsync(
        Guid sellerId,
        Guid listingId,
        Guid mediaId,
        CancellationToken ct)
    {
        var listing = await db.MarketplaceListings.FirstOrDefaultAsync(l => l.Id == listingId, ct);
        if (listing is null)
        {
            return PropertyServiceResult<object>.Fail(StatusCodes.Status404NotFound, "Property listing not found.");
        }
        if (listing.SellerId != sellerId)
        {
            return PropertyServiceResult<object>.Fail(StatusCodes.Status403Forbidden, "You do not own this property listing.");
        }

        if (!CanEditListingMedia(listing.Status))
            return PropertyServiceResult<object>.Fail(StatusCodes.Status409Conflict, "Attachments cannot be changed in this listing status.");

        var media = await db.ListingMedia.FirstOrDefaultAsync(m => m.Id == mediaId && m.ListingId == listingId, ct);
        if (media is null)
        {
            return PropertyServiceResult<object>.Fail(StatusCodes.Status404NotFound, "Media not found.");
        }

        var wasCover = media.IsCover;
        db.ListingMedia.Remove(media);

        if (wasCover)
        {
            var nextPhoto = await db.ListingMedia
                .Where(m => m.ListingId == listingId && m.Kind == ListingMediaKind.Photo && m.Id != mediaId)
                .OrderBy(m => m.SortOrder)
                .FirstOrDefaultAsync(ct);
            if (nextPhoto is not null)
            {
                nextPhoto.IsCover = true;
            }
        }

        RecordMediaChange(listing, sellerId);
        if (!await SaveListingChangeAsync(ct))
            return PropertyServiceResult<object>.Fail(StatusCodes.Status409Conflict, "Listing changed while removing media. Reload and try again.");

        return PropertyServiceResult<object>.Ok(new { deleted = true });
    }

    public async Task<PropertyServiceResult<PagedResponse<PublicPropertyDto>>> BrowsePublicAsync(
        string? query,
        LandUsage? landUsage,
        string? district,
        decimal? minPrice,
        decimal? maxPrice,
        decimal? minExtentCent,
        decimal? maxExtentCent,
        string? sort,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var baseQuery = PublicEligibleListingsQuery();

        if (landUsage.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Listing.LandUsage == landUsage.Value);
        }
        if (!string.IsNullOrWhiteSpace(district))
        {
            var d = district.Trim().ToLower();
            baseQuery = baseQuery.Where(x => x.Listing.District.ToLower().Contains(d));
        }
        if (minPrice.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Listing.AskingPriceTotal >= minPrice.Value);
        }
        if (maxPrice.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Listing.AskingPriceTotal <= maxPrice.Value);
        }
        if (minExtentCent.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Listing.ExtentCent >= minExtentCent.Value);
        }
        if (maxExtentCent.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.Listing.ExtentCent <= maxExtentCent.Value);
        }
        if (!string.IsNullOrWhiteSpace(query))
        {
            var q = query.Trim().ToLower();
            baseQuery = baseQuery.Where(x =>
                x.Listing.Title.ToLower().Contains(q) ||
                x.Listing.Locality.ToLower().Contains(q) ||
                x.Listing.District.ToLower().Contains(q) ||
                (x.Listing.Taluk != null && x.Listing.Taluk.ToLower().Contains(q)));
        }

        baseQuery = (sort ?? "newest").ToLowerInvariant() switch
        {
            "price_asc" => baseQuery.OrderBy(x => x.Listing.AskingPriceTotal),
            "price_desc" => baseQuery.OrderByDescending(x => x.Listing.AskingPriceTotal),
            "extent_desc" => baseQuery.OrderByDescending(x => x.Listing.ExtentCent),
            _ => baseQuery.OrderByDescending(x => x.Listing.PublishedAtUtc ?? x.Listing.UpdatedAtUtc)
        };

        var rows = await baseQuery.Skip((page - 1) * pageSize).Take(pageSize + 1).ToListAsync(ct);
        var items = new List<PublicPropertyDto>();
        foreach (var row in rows.Take(pageSize))
        {
            var photos = await LoadMediaAsync(row.Listing.Id, ListingMediaKind.Photo, ct);
            items.Add(ToPublicDto(row.Listing, row.User, photos, null));
        }

        return PropertyServiceResult<PagedResponse<PublicPropertyDto>>.Ok(new PagedResponse<PublicPropertyDto>
        {
            Page = page,
            PageSize = pageSize,
            HasMore = rows.Count > pageSize,
            Items = items
        });
    }

    public async Task<PropertyServiceResult<PagedResponse<PublicPropertyDto>>> SearchMapAsync(
        double latitude,
        double longitude,
        double radiusMeters,
        LandUsage? landUsage,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        if (latitude is < -90 or > 90 || longitude is < -180 or > 180)
        {
            return PropertyServiceResult<PagedResponse<PublicPropertyDto>>.Fail(StatusCodes.Status400BadRequest, "Valid coordinates are required.");
        }

        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var clampedRadius = Math.Clamp(radiusMeters <= 0 ? 25000 : radiusMeters, 500, 100000);

        var query = PublicEligibleListingsQuery();
        if (landUsage.HasValue)
        {
            query = query.Where(x => x.Listing.LandUsage == landUsage.Value);
        }

        var candidates = await query.ToListAsync(ct);
        var withinRadius = candidates
            .Select(x => new
            {
                x.Listing,
                x.User,
                DistanceMeters = HaversineMeters(latitude, longitude, x.Listing.Coordinates.Latitude, x.Listing.Coordinates.Longitude)
            })
            .Where(x => x.DistanceMeters <= clampedRadius)
            .OrderBy(x => x.DistanceMeters)
            .ToList();

        var pageRows = withinRadius.Skip((page - 1) * pageSize).Take(pageSize + 1).ToList();
        var items = new List<PublicPropertyDto>();
        foreach (var row in pageRows.Take(pageSize))
        {
            var photos = await LoadMediaAsync(row.Listing.Id, ListingMediaKind.Photo, ct);
            items.Add(ToPublicDto(row.Listing, row.User, photos, Math.Round(row.DistanceMeters, 1)));
        }

        return PropertyServiceResult<PagedResponse<PublicPropertyDto>>.Ok(new PagedResponse<PublicPropertyDto>
        {
            Page = page,
            PageSize = pageSize,
            HasMore = pageRows.Count > pageSize,
            Items = items
        });
    }

    public async Task<PropertyServiceResult<PublicPropertyDetailDto>> GetPublicDetailAsync(Guid listingId, CancellationToken ct)
    {
        var row = await PublicEligibleListingsQuery()
            .FirstOrDefaultAsync(x => x.Listing.Id == listingId, ct);
        if (row is null)
        {
            return PropertyServiceResult<PublicPropertyDetailDto>.Fail(StatusCodes.Status404NotFound, "Published property not found.");
        }

        var photos = await LoadMediaAsync(row.Listing.Id, ListingMediaKind.Photo, ct);
        return PropertyServiceResult<PublicPropertyDetailDto>.Ok(new PublicPropertyDetailDto
        {
            Property = ToPublicDto(row.Listing, row.User, photos, null)
        });
    }

    public async Task<PropertyServiceResult<PagedResponse<AdminPropertyDto>>> GetAdminQueueAsync(
        Guid adminId,
        ListingStatus? status,
        int page,
        int pageSize,
        CancellationToken ct,
        string? search = null,
        ListingSaleStatus? saleStatus = null)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return PropertyServiceResult<PagedResponse<AdminPropertyDto>>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var text = Clean(search)?.ToLowerInvariant();
        var query = from listing in db.MarketplaceListings.AsNoTracking()
                    join user in db.Users.AsNoTracking() on listing.SellerId equals user.Id
                    join profile in db.SellerProfiles.AsNoTracking() on listing.SellerId equals profile.UserId into profiles
                    from profile in profiles.DefaultIfEmpty()
                    where (!status.HasValue || listing.Status == status.Value) &&
                          (!saleStatus.HasValue || listing.SaleStatus == saleStatus.Value) &&
                          (text == null || listing.Title.ToLower().Contains(text) ||
                           listing.Locality.ToLower().Contains(text) || listing.District.ToLower().Contains(text) ||
                           user.FullName.ToLower().Contains(text) || user.Email.ToLower().Contains(text) ||
                           (listing.SurveyNumber != null && listing.SurveyNumber.ToLower().Contains(text)))
                    orderby listing.UpdatedAtUtc descending, listing.Id
                    select new { listing, user, sellerStatus = profile != null ? profile.Status : SellerStatus.NotApplied };

        var rows = await query.Skip((page - 1) * pageSize).Take(pageSize + 1).ToListAsync(ct);
        var items = new List<AdminPropertyDto>();
        foreach (var row in rows.Take(pageSize))
        {
            var media = await LoadMediaAsync(row.listing.Id, null, ct);
            var history = await LoadModerationHistoryAsync(row.listing.Id, ct);
            items.Add(new AdminPropertyDto
            {
                Listing = ToSellerDto(row.listing, media),
                SellerId = row.user.Id,
                SellerName = row.user.FullName,
                SellerEmail = row.user.Email,
                SellerPhone = row.user.PhoneNumber,
                SellerType = row.user.SellerType,
                IsSellerVerified = row.user.IsSellerVerified,
                SellerStatus = row.sellerStatus,
                ModerationHistory = history
            });
        }

        return PropertyServiceResult<PagedResponse<AdminPropertyDto>>.Ok(new PagedResponse<AdminPropertyDto>
        {
            Page = page,
            PageSize = pageSize,
            HasMore = rows.Count > pageSize,
            Items = items
        });
    }

    public async Task<PropertyServiceResult<AdminPropertyDto>> GetAdminDetailAsync(
        Guid adminId,
        Guid listingId,
        CancellationToken ct)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        var row = await (
            from listing in db.MarketplaceListings.AsNoTracking()
            join user in db.Users.AsNoTracking() on listing.SellerId equals user.Id
            join profile in db.SellerProfiles.AsNoTracking() on listing.SellerId equals profile.UserId into profiles
            from profile in profiles.DefaultIfEmpty()
            where listing.Id == listingId
            select new { listing, user, sellerStatus = profile != null ? profile.Status : SellerStatus.NotApplied }
        ).FirstOrDefaultAsync(ct);

        if (row is null)
        {
            return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status404NotFound, "Property listing not found.");
        }

        var media = await LoadMediaAsync(row.listing.Id, null, ct);
        var history = await LoadModerationHistoryAsync(row.listing.Id, ct);
        return PropertyServiceResult<AdminPropertyDto>.Ok(new AdminPropertyDto
        {
            Listing = ToSellerDto(row.listing, media),
            SellerId = row.user.Id,
            SellerName = row.user.FullName,
            SellerEmail = row.user.Email,
            SellerPhone = row.user.PhoneNumber,
            SellerType = row.user.SellerType,
            IsSellerVerified = row.user.IsSellerVerified,
            SellerStatus = row.sellerStatus,
            ModerationHistory = history
        });
    }

    public async Task<PropertyServiceResult<AdminPropertyDto>> ModerateAsync(
        Guid adminId,
        Guid listingId,
        ModeratePropertyRequest request,
        CancellationToken ct)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        var listing = await db.MarketplaceListings.FirstOrDefaultAsync(l => l.Id == listingId, ct);
        if (listing is null)
        {
            return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status404NotFound, "Property listing not found.");
        }
        if (listing.SellerId == adminId)
        {
            return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status403Forbidden, "Administrators cannot moderate their own property listing.");
        }
        if (request.Version != listing.Version)
        {
            return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status409Conflict, "Listing has changed. Reload before moderating.");
        }

        if (request.Decision is not (ListingStatus.Active or ListingStatus.Rejected or ListingStatus.NeedsChanges or ListingStatus.Suspended))
        {
            return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status400BadRequest, "Unsupported moderation decision.");
        }

        var allowed = request.Decision switch
        {
            ListingStatus.Suspended => listing.Status == ListingStatus.Active,
            ListingStatus.NeedsChanges => listing.Status is ListingStatus.PendingReview or ListingStatus.Suspended,
            ListingStatus.Active or ListingStatus.Rejected => listing.Status == ListingStatus.PendingReview,
            _ => false
        };
        if (!allowed)
            return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status409Conflict, "This decision is unavailable for the current listing status.");

        var reason = Clean(request.Reason);
        var notes = Clean(request.Notes);
        if (request.Decision != ListingStatus.Active && string.IsNullOrWhiteSpace(reason))
        {
            return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status400BadRequest, "A reason is required when rejecting, requesting corrections, or suspending a listing.");
        }

        if (reason?.Length > 1000 || notes?.Length > 1000)
            return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status400BadRequest, "Reasons and notes may contain up to 1,000 characters.");

        if (request.Decision == ListingStatus.Active)
        {
            var sellerApproved = await (from profile in db.SellerProfiles.AsNoTracking()
                join owner in db.Users.AsNoTracking() on profile.UserId equals owner.Id
                where profile.UserId == listing.SellerId && profile.Status == SellerStatus.Approved &&
                      owner.AccountStatus == AccountStatus.Active
                select owner.Id).AnyAsync(ct);
            if (!sellerApproved)
            {
                return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status409Conflict, "Cannot publish a listing whose seller is not currently approved.");
            }
            if (!await HasSubmissionMediaAsync(listing.Id, ct))
                return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status409Conflict,
                    "Request corrections for listings without a property photo and private verification document.");
        }

        var prev = listing.Status;
        var now = DateTime.UtcNow;
        listing.Status = request.Decision;
        listing.RejectionReason = request.Decision == ListingStatus.Active ? null : reason;
        listing.ModerationNotes = notes;
        listing.ReviewedByUserId = adminId;
        listing.UpdatedAtUtc = now;
        listing.Version++;

        if (request.Decision == ListingStatus.Active)
        {
            listing.PublishedAtUtc ??= now;
            listing.SaleStatus = ListingSaleStatus.Available;
        }
        else if (request.Decision == ListingStatus.Suspended)
        {
            listing.SaleStatus = ListingSaleStatus.Unpublished;
        }

        db.ListingModerationChanges.Add(new ListingModerationChangeEntity
        {
            Id = Guid.NewGuid(),
            ListingId = listing.Id,
            ActorUserId = adminId,
            PreviousStatus = prev,
            NewStatus = request.Decision,
            ListingVersion = listing.Version,
            Reason = reason,
            Notes = notes,
            CreatedAtUtc = now
        });

        if (!await SaveListingChangeAsync(ct))
            return PropertyServiceResult<AdminPropertyDto>.Fail(StatusCodes.Status409Conflict, "Listing has changed. Reload before moderating.");

        return await GetAdminDetailAsync(adminId, listingId, ct);
    }

    private async Task<bool> HasSubmissionMediaAsync(Guid listingId, CancellationToken ct)
    {
        var kinds = await db.ListingMedia.Where(media => media.ListingId == listingId)
            .Select(media => media.Kind).Distinct().ToListAsync(ct);
        return kinds.Contains(ListingMediaKind.Photo) && kinds.Contains(ListingMediaKind.VerificationDocument);
    }

    internal static bool CanEditListingMedia(ListingStatus status) =>
        status is ListingStatus.Draft or ListingStatus.Rejected or ListingStatus.NeedsChanges or ListingStatus.Active;

    private void RecordMediaChange(MarketplaceListingEntity listing, Guid sellerId)
    {
        var now = DateTime.UtcNow;
        listing.UpdatedAtUtc = now;
        listing.Version++;
        if (listing.Status != ListingStatus.Active) return;

        listing.Status = ListingStatus.NeedsChanges;
        listing.PublishedAtUtc = null;
        listing.RejectionReason = "Attachments changed. Submit the property for a new review.";
        db.ListingModerationChanges.Add(new ListingModerationChangeEntity
        {
            Id = Guid.NewGuid(), ListingId = listing.Id, ActorUserId = sellerId,
            PreviousStatus = ListingStatus.Active, NewStatus = ListingStatus.NeedsChanges,
            ListingVersion = listing.Version, Reason = listing.RejectionReason, CreatedAtUtc = now
        });
    }

    private async Task<bool> SaveListingChangeAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_listing_moderation_changes_listing_id_listing_version"
        })
        {
            // PostgreSQL can see the conflicting history insert before the versioned update.
            return false;
        }
    }

    private sealed class PublicRow
    {
        public MarketplaceListingEntity Listing { get; init; } = null!;
        public UserEntity User { get; init; } = null!;
    }

    private IQueryable<PublicRow> PublicEligibleListingsQuery() =>
        from listing in db.MarketplaceListings.AsNoTracking()
        join user in db.Users.AsNoTracking() on listing.SellerId equals user.Id
        join profile in db.SellerProfiles.AsNoTracking() on listing.SellerId equals profile.UserId
        where listing.Status == ListingStatus.Active &&
              listing.SaleStatus == ListingSaleStatus.Available &&
              user.AccountStatus == AccountStatus.Active &&
              profile.Status == SellerStatus.Approved
        select new PublicRow { Listing = listing, User = user };

    private async Task<(UserEntity? User, SellerProfileEntity? Profile, PropertyServiceResult<object>? Error)> EnsureApprovedSellerAsync(
        Guid sellerId,
        CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == sellerId, ct);
        if (user is null || user.AccountStatus != AccountStatus.Active)
        {
            return (null, null, PropertyServiceResult<object>.Fail(StatusCodes.Status403Forbidden, "Active account is required."));
        }

        var profile = await db.SellerProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == sellerId, ct);
        if (profile is null || profile.Status != SellerStatus.Approved)
        {
            return (null, null, PropertyServiceResult<object>.Fail(StatusCodes.Status403Forbidden, "Approved seller verification is required to manage properties."));
        }

        return (user, profile, null);
    }

    private async Task<bool> IsActiveAdminAsync(Guid adminId, CancellationToken ct) =>
        await db.Users.AsNoTracking().AnyAsync(
            u => u.Id == adminId && u.Role == UserRole.Administrator && u.AccountStatus == AccountStatus.Active,
            ct);

    private async Task<List<PropertyMediaDto>> LoadMediaAsync(Guid listingId, ListingMediaKind? kindFilter, CancellationToken ct)
    {
        var query = db.ListingMedia.AsNoTracking()
            .Where(m => m.ListingId == listingId && (!kindFilter.HasValue || m.Kind == kindFilter.Value))
            .OrderByDescending(m => m.IsCover)
            .ThenBy(m => m.SortOrder)
            .ThenBy(m => m.CreatedAtUtc);

        var items = await query.ToListAsync(ct);
        return items.Select(ToMediaDto).ToList();
    }

    private async Task<List<ModerationHistoryItemDto>> LoadModerationHistoryAsync(Guid listingId, CancellationToken ct) =>
        await db.ListingModerationChanges.AsNoTracking()
            .Where(h => h.ListingId == listingId)
            .OrderByDescending(h => h.CreatedAtUtc)
            .Select(h => new ModerationHistoryItemDto
            {
                PreviousStatus = h.PreviousStatus,
                NewStatus = h.NewStatus,
                ListingVersion = h.ListingVersion,
                Reason = h.Reason,
                Notes = h.Notes,
                ActorUserId = h.ActorUserId,
                CreatedAtUtc = h.CreatedAtUtc
            })
            .ToListAsync(ct);

    internal static (decimal ExtentCent, decimal ExtentSqFt, decimal RatePerCent, decimal RatePerSqFt) ComputeNormalizedMetrics(
        decimal area,
        PropertyAreaUnit unit,
        decimal askingPriceTotal)
    {
        decimal extentCent = unit switch
        {
            PropertyAreaUnit.Cents => Math.Round(area, 4),
            PropertyAreaUnit.Acres => Math.Round(area * CentsPerAcre, 4),
            PropertyAreaUnit.SquareFeet => Math.Round(area / SqFtPerCent, 4),
            _ => Math.Round(area, 4)
        };

        var extentSqFt = Math.Round(extentCent * SqFtPerCent, 2);
        var ratePerCent = extentCent > 0 ? Math.Round(askingPriceTotal / extentCent, 2) : 0m;
        var ratePerSqFt = extentSqFt > 0 ? Math.Round(askingPriceTotal / extentSqFt, 2) : 0m;
        return (extentCent, extentSqFt, ratePerCent, ratePerSqFt);
    }

    private static string? ValidateUpsertRequest(PropertyUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 250)
            return "A property title (max 250 characters) is required.";
        if (string.IsNullOrWhiteSpace(request.Locality) || request.Locality.Trim().Length > 150)
            return "Locality is required.";
        if (string.IsNullOrWhiteSpace(request.District) || request.District.Trim().Length > 100)
            return "District is required.";
        if (request.Area <= 0)
            return "Property extent must be positive.";
        if (request.AskingPriceTotal <= 0)
            return "Asking price must be positive.";
        if (request.Latitude is < -90 or > 90 || request.Longitude is < -180 or > 180 || (request.Latitude == 0 && request.Longitude == 0))
            return "Valid property latitude and longitude are required.";
        return null;
    }

    private static string? ValidateMagicBytesAndExtension(ListingMediaKind kind, string fileName, string contentType, byte[] bytes)
    {
        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF &&
            (ext is ".jpg" or ".jpeg" or "" || contentType.Contains("jpeg", StringComparison.OrdinalIgnoreCase)))
        {
            return "image/jpeg";
        }
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
        {
            return "image/png";
        }
        if (bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
        {
            return "image/webp";
        }
        if (kind == ListingMediaKind.VerificationDocument &&
            bytes.Length >= 4 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46)
        {
            return "application/pdf";
        }
        return null;
    }

    private static string ComputeFingerprint(PropertyUpsertRequest request)
    {
        var raw = $"{request.District.Trim().ToLowerInvariant()}|{request.Locality.Trim().ToLowerInvariant()}|{request.SurveyNumber?.Trim().ToLowerInvariant()}|{request.Latitude:F4}|{request.Longitude:F4}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    internal static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371000.0;
        var dLat = (lat2 - lat1) * Math.PI / 180.0;
        var dLon = (lon2 - lon1) * Math.PI / 180.0;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static PropertyMediaDto ToMediaDto(ListingMediaEntity media) => new()
    {
        Id = media.Id,
        Kind = media.Kind,
        ContentType = media.ContentType,
        IsCover = media.IsCover,
        SortOrder = media.SortOrder,
        Url = $"/api/v1/properties/{media.ListingId}/media/{media.Id}",
        CreatedAtUtc = media.CreatedAtUtc
    };

    private static PublicPropertyDto ToPublicDto(
        MarketplaceListingEntity listing,
        UserEntity seller,
        List<PropertyMediaDto> photos,
        double? distanceMeters) => new()
    {
        Id = listing.Id,
        Title = listing.Title,
        Description = listing.Description,
        LandUsage = listing.LandUsage,
        ExtentCent = listing.ExtentCent,
        ExtentSqFt = listing.ExtentSqFt,
        AskingPriceTotal = listing.AskingPriceTotal,
        AskingRatePerCent = listing.AskingRatePerCent,
        AskingRatePerSqFt = listing.AskingRatePerSqFt,
        AskingRatePerAcre = Math.Round(listing.AskingRatePerCent * 100m, 2),
        Negotiable = listing.Negotiable,
        State = listing.State,
        District = listing.District,
        Taluk = listing.Taluk,
        Locality = listing.Locality,
        Village = listing.Village,
        ApproximateLatitude = Math.Round(listing.Coordinates.Latitude, 2),
        ApproximateLongitude = Math.Round(listing.Coordinates.Longitude, 2),
        RoadAccess = listing.Features.RoadAccess,
        RoadWidthFeet = listing.Features.RoadWidthFeet,
        WaterAvailable = listing.Features.WaterAvailable ?? false,
        ElectricityAvailable = listing.Features.ElectricityAvailable ?? false,
        Fenced = listing.Features.Fenced ?? false,
        PlotDimensions = listing.Features.PlotDimensions,
        ApprovalDetails = listing.Features.ApprovalDetails,
        SellerDisplayName = seller.FullName,
        SellerType = seller.SellerType,
        IsSellerVerified = seller.IsSellerVerified,
        CoverPhotoUrl = photos.FirstOrDefault(p => p.IsCover)?.Url ?? photos.FirstOrDefault()?.Url,
        Photos = photos,
        PublishedAtUtc = listing.PublishedAtUtc,
        DistanceMeters = distanceMeters
    };

    private static SellerPropertyDto ToSellerDto(MarketplaceListingEntity listing, List<PropertyMediaDto> media) => new()
    {
        Id = listing.Id,
        Title = listing.Title,
        Description = listing.Description,
        LandUsage = listing.LandUsage,
        EnteredArea = listing.EnteredArea ?? listing.ExtentCent,
        EnteredAreaUnit = listing.EnteredAreaUnit ?? PropertyAreaUnit.Cents,
        ExtentCent = listing.ExtentCent,
        ExtentSqFt = listing.ExtentSqFt,
        AskingPriceTotal = listing.AskingPriceTotal,
        AskingRatePerCent = listing.AskingRatePerCent,
        AskingRatePerSqFt = listing.AskingRatePerSqFt,
        AskingRatePerAcre = Math.Round(listing.AskingRatePerCent * 100m, 2),
        Negotiable = listing.Negotiable,
        PricingNotes = listing.PricingNotes,
        Latitude = listing.Coordinates.Latitude,
        Longitude = listing.Coordinates.Longitude,
        Locality = listing.Locality,
        Village = listing.Village,
        Taluk = listing.Taluk,
        District = listing.District,
        State = listing.State,
        StreetAddress = listing.StreetAddress,
        Landmark = listing.Landmark,
        SurveyNumber = listing.SurveyNumber,
        LandClassification = listing.LandClassification,
        SellerRelationship = listing.SellerRelationship,
        RoadAccess = listing.Features.RoadAccess,
        RoadWidthFeet = listing.Features.RoadWidthFeet,
        RoadFrontageFeet = listing.Features.RoadFrontageFeet,
        WaterAvailable = listing.Features.WaterAvailable ?? false,
        ElectricityAvailable = listing.Features.ElectricityAvailable ?? false,
        Fenced = listing.Features.Fenced ?? false,
        PlotDimensions = listing.Features.PlotDimensions,
        ApprovalDetails = listing.Features.ApprovalDetails,
        Status = listing.Status,
        SaleStatus = listing.SaleStatus,
        RejectionReason = listing.RejectionReason,
        ModerationNotes = listing.ModerationNotes,
        Version = listing.Version,
        PublishedAtUtc = listing.PublishedAtUtc,
        CreatedAtUtc = listing.CreatedAtUtc,
        UpdatedAtUtc = listing.UpdatedAtUtc,
        Media = media
    };
}
