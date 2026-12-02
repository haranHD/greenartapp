using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Services.Marketplace;

public sealed record InteractionServiceResult<T>(
    bool IsSuccess,
    int StatusCode,
    T? Data,
    string? ErrorMessage)
{
    public static InteractionServiceResult<T> Ok(T data, int statusCode = StatusCodes.Status200OK) =>
        new(true, statusCode, data, null);

    public static InteractionServiceResult<T> Fail(int statusCode, string errorMessage) =>
        new(false, statusCode, default, errorMessage);
}

public interface IMarketplaceInteractionService
{
    Task<InteractionServiceResult<object>> AddFavouriteAsync(Guid userId, Guid listingId, CancellationToken ct);
    Task<InteractionServiceResult<object>> RemoveFavouriteAsync(Guid userId, Guid listingId, CancellationToken ct);
    Task<InteractionServiceResult<List<FavouriteListingDto>>> GetMyFavouritesAsync(Guid userId, CancellationToken ct);

    Task<InteractionServiceResult<EnquiryDto>> CreateEnquiryAsync(Guid buyerId, Guid listingId, CreateEnquiryRequest request, CancellationToken ct);
    Task<InteractionServiceResult<List<EnquiryDto>>> GetBuyerEnquiriesAsync(Guid buyerId, CancellationToken ct);
    Task<InteractionServiceResult<List<EnquiryDto>>> GetSellerEnquiriesAsync(Guid sellerId, Guid? listingId, EnquiryStatus? status, CancellationToken ct);
    Task<InteractionServiceResult<EnquiryDto>> UpdateSellerEnquiryStatusAsync(Guid sellerId, Guid enquiryId, UpdateEnquiryStatusRequest request, CancellationToken ct);

    Task<InteractionServiceResult<AdminEnquiryQueueResponse>> GetAdminEnquiriesAsync(
        Guid adminId, EnquiryStatus? status, Guid? listingId, Guid? sellerId, int page, int pageSize, CancellationToken ct);
    Task<InteractionServiceResult<EnquiryDto>> UpdateAdminEnquiryStatusAsync(Guid adminId, Guid enquiryId, UpdateEnquiryStatusRequest request, CancellationToken ct);
}

public sealed class MarketplaceInteractionService(GreenartDbContext db) : IMarketplaceInteractionService
{
    public async Task<InteractionServiceResult<object>> AddFavouriteAsync(Guid userId, Guid listingId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.AccountStatus != AccountStatus.Active)
        {
            return InteractionServiceResult<object>.Fail(StatusCodes.Status403Forbidden, "Active customer account is required.");
        }

        var isPublished = await (
            from listing in db.MarketplaceListings.AsNoTracking()
            join seller in db.Users.AsNoTracking() on listing.SellerId equals seller.Id
            join profile in db.SellerProfiles.AsNoTracking() on listing.SellerId equals profile.UserId
            where listing.Id == listingId &&
                  listing.Status == ListingStatus.Active &&
                  listing.SaleStatus == ListingSaleStatus.Available &&
                  seller.AccountStatus == AccountStatus.Active &&
                  profile.Status == SellerStatus.Approved
            select listing.Id
        ).AnyAsync(ct);

        if (!isPublished)
        {
            return InteractionServiceResult<object>.Fail(StatusCodes.Status404NotFound, "Published property not found.");
        }

        var existing = await db.ListingFavourites.FindAsync([userId, listingId], ct);
        if (existing is not null)
        {
            return InteractionServiceResult<object>.Ok(new { saved = true, listingId });
        }

        db.ListingFavourites.Add(new ListingFavouriteEntity
        {
            UserId = userId,
            ListingId = listingId,
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);

        return InteractionServiceResult<object>.Ok(new { saved = true, listingId }, StatusCodes.Status201Created);
    }

    public async Task<InteractionServiceResult<object>> RemoveFavouriteAsync(Guid userId, Guid listingId, CancellationToken ct)
    {
        var existing = await db.ListingFavourites.FindAsync([userId, listingId], ct);
        if (existing is not null)
        {
            db.ListingFavourites.Remove(existing);
            await db.SaveChangesAsync(ct);
        }

        return InteractionServiceResult<object>.Ok(new { saved = false, listingId });
    }

    public async Task<InteractionServiceResult<List<FavouriteListingDto>>> GetMyFavouritesAsync(Guid userId, CancellationToken ct)
    {
        var rows = await (
            from fav in db.ListingFavourites.AsNoTracking()
            join listing in db.MarketplaceListings.AsNoTracking() on fav.ListingId equals listing.Id
            join sellerProfile in db.SellerProfiles.AsNoTracking() on listing.SellerId equals sellerProfile.UserId into profiles
            from sellerProfile in profiles.DefaultIfEmpty()
            where fav.UserId == userId
            orderby fav.CreatedAtUtc descending
            select new
            {
                fav,
                listing,
                sellerApproved = sellerProfile != null && sellerProfile.Status == SellerStatus.Approved
            }
        ).ToListAsync(ct);

        var result = new List<FavouriteListingDto>();
        foreach (var row in rows)
        {
            var isAvailable = row.listing.Status == ListingStatus.Active &&
                              row.listing.SaleStatus == ListingSaleStatus.Available &&
                              row.sellerApproved;

            string? coverUrl = null;
            if (isAvailable)
            {
                var coverId = await db.ListingMedia.AsNoTracking()
                    .Where(m => m.ListingId == row.listing.Id && m.Kind == ListingMediaKind.Photo)
                    .OrderByDescending(m => m.IsCover)
                    .ThenBy(m => m.SortOrder)
                    .Select(m => (Guid?)m.Id)
                    .FirstOrDefaultAsync(ct);
                if (coverId.HasValue)
                {
                    coverUrl = $"/api/v1/properties/{row.listing.Id}/media/{coverId.Value}";
                }
            }

            result.Add(new FavouriteListingDto
            {
                ListingId = row.listing.Id,
                SavedAtUtc = row.fav.CreatedAtUtc,
                IsAvailable = isAvailable,
                ListingStatus = row.listing.Status,
                SaleStatus = row.listing.SaleStatus,
                Title = isAvailable ? row.listing.Title : $"{row.listing.Locality} Plot (No longer available)",
                Locality = row.listing.Locality,
                District = row.listing.District,
                LandUsage = row.listing.LandUsage,
                ExtentCent = isAvailable ? row.listing.ExtentCent : 0m,
                AskingPriceTotal = isAvailable ? row.listing.AskingPriceTotal : 0m,
                AskingRatePerCent = isAvailable ? row.listing.AskingRatePerCent : 0m,
                CoverPhotoUrl = coverUrl
            });
        }

        return InteractionServiceResult<List<FavouriteListingDto>>.Ok(result);
    }

    public async Task<InteractionServiceResult<EnquiryDto>> CreateEnquiryAsync(
        Guid buyerId,
        Guid listingId,
        CreateEnquiryRequest request,
        CancellationToken ct)
    {
        var buyer = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == buyerId, ct);
        if (buyer is null || buyer.AccountStatus != AccountStatus.Active)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status403Forbidden, "Active customer account is required.");
        }

        var target = await (
            from listing in db.MarketplaceListings.AsNoTracking()
            join seller in db.Users.AsNoTracking() on listing.SellerId equals seller.Id
            join profile in db.SellerProfiles.AsNoTracking() on listing.SellerId equals profile.UserId into profiles
            from profile in profiles.DefaultIfEmpty()
            where listing.Id == listingId
            select new { listing, seller, sellerApproved = profile != null && profile.Status == SellerStatus.Approved }
        ).FirstOrDefaultAsync(ct);

        if (target is null)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status404NotFound, "Property listing not found.");
        }

        if (target.listing.SellerId == buyerId)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status400BadRequest, "You cannot submit an enquiry on your own property.");
        }

        if (target.listing.Status != ListingStatus.Active ||
            target.listing.SaleStatus != ListingSaleStatus.Available ||
            target.seller.AccountStatus != AccountStatus.Active ||
            !target.sellerApproved)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(
                StatusCodes.Status409Conflict,
                "This property is no longer accepting new enquiries.");
        }

        var message = request.Message?.Trim();
        if (string.IsNullOrWhiteSpace(message) || message.Length > 2000)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status400BadRequest, "An enquiry message (1 to 2000 characters) is required.");
        }

        if (request.OfferedPriceTotal.HasValue && request.OfferedPriceTotal.Value <= 0)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status400BadRequest, "Offered price must be positive.");
        }

        var recentWindow = DateTime.UtcNow.AddMinutes(-5);
        var duplicate = await db.ListingEnquiries.AsNoTracking()
            .AnyAsync(e => e.ListingId == listingId &&
                           e.BuyerUserId == buyerId &&
                           (e.SubmittedAtUtc >= recentWindow || (e.Status == EnquiryStatus.Submitted && e.Message == message)), ct);
        if (duplicate)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(
                StatusCodes.Status409Conflict,
                "A recent or identical enquiry for this property has already been submitted.");
        }

        var now = DateTime.UtcNow;
        var entity = new ListingEnquiryEntity
        {
            Id = Guid.NewGuid(),
            ListingId = listingId,
            BuyerUserId = buyerId,
            OfferedPriceTotal = request.OfferedPriceTotal,
            Message = message,
            Status = EnquiryStatus.Submitted,
            ShareContact = request.ShareContact,
            SubmittedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.ListingEnquiries.Add(entity);
        await db.SaveChangesAsync(ct);

        return InteractionServiceResult<EnquiryDto>.Ok(
            ToEnquiryDto(entity, target.listing, buyer, target.seller, includeBuyerContact: true),
            StatusCodes.Status201Created);
    }

    public async Task<InteractionServiceResult<List<EnquiryDto>>> GetBuyerEnquiriesAsync(Guid buyerId, CancellationToken ct)
    {
        var rows = await (
            from enquiry in db.ListingEnquiries.AsNoTracking()
            join listing in db.MarketplaceListings.AsNoTracking() on enquiry.ListingId equals listing.Id
            join buyer in db.Users.AsNoTracking() on enquiry.BuyerUserId equals buyer.Id
            join seller in db.Users.AsNoTracking() on listing.SellerId equals seller.Id
            where enquiry.BuyerUserId == buyerId
            orderby enquiry.SubmittedAtUtc descending
            select new { enquiry, listing, buyer, seller }
        ).ToListAsync(ct);

        return InteractionServiceResult<List<EnquiryDto>>.Ok(
            rows.Select(r => ToEnquiryDto(r.enquiry, r.listing, r.buyer, r.seller, includeBuyerContact: true)).ToList());
    }

    public async Task<InteractionServiceResult<List<EnquiryDto>>> GetSellerEnquiriesAsync(
        Guid sellerId,
        Guid? listingId,
        EnquiryStatus? status,
        CancellationToken ct)
    {
        var rows = await (
            from enquiry in db.ListingEnquiries.AsNoTracking()
            join listing in db.MarketplaceListings.AsNoTracking() on enquiry.ListingId equals listing.Id
            join buyer in db.Users.AsNoTracking() on enquiry.BuyerUserId equals buyer.Id
            join seller in db.Users.AsNoTracking() on listing.SellerId equals seller.Id
            where listing.SellerId == sellerId &&
                  (!listingId.HasValue || listing.Id == listingId.Value) &&
                  (!status.HasValue || enquiry.Status == status.Value)
            orderby enquiry.SubmittedAtUtc descending
            select new { enquiry, listing, buyer, seller }
        ).ToListAsync(ct);

        return InteractionServiceResult<List<EnquiryDto>>.Ok(
            rows.Select(r => ToEnquiryDto(r.enquiry, r.listing, r.buyer, r.seller, includeBuyerContact: r.enquiry.ShareContact)).ToList());
    }

    public async Task<InteractionServiceResult<EnquiryDto>> UpdateSellerEnquiryStatusAsync(
        Guid sellerId,
        Guid enquiryId,
        UpdateEnquiryStatusRequest request,
        CancellationToken ct)
    {
        if (!Enum.IsDefined(request.Status) || request.Status == EnquiryStatus.Submitted)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status400BadRequest, "Valid enquiry status (Contacted, Closed, Spam) is required.");
        }

        var enquiry = await db.ListingEnquiries.FirstOrDefaultAsync(e => e.Id == enquiryId, ct);
        if (enquiry is null)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status404NotFound, "Enquiry not found.");
        }

        var listing = await db.MarketplaceListings.AsNoTracking().FirstOrDefaultAsync(l => l.Id == enquiry.ListingId, ct);
        if (listing is null)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status404NotFound, "Listing not found.");
        }

        if (listing.SellerId != sellerId)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status403Forbidden, "You can only manage enquiries for your own properties.");
        }

        enquiry.Status = request.Status;
        enquiry.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var buyer = await db.Users.AsNoTracking().FirstAsync(u => u.Id == enquiry.BuyerUserId, ct);
        var seller = await db.Users.AsNoTracking().FirstAsync(u => u.Id == listing.SellerId, ct);

        return InteractionServiceResult<EnquiryDto>.Ok(
            ToEnquiryDto(enquiry, listing, buyer, seller, includeBuyerContact: enquiry.ShareContact));
    }

    public async Task<InteractionServiceResult<AdminEnquiryQueueResponse>> GetAdminEnquiriesAsync(
        Guid adminId,
        EnquiryStatus? status,
        Guid? listingId,
        Guid? sellerId,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return InteractionServiceResult<AdminEnquiryQueueResponse>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var allStats = await db.ListingEnquiries.AsNoTracking()
            .GroupBy(e => e.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var query = from enquiry in db.ListingEnquiries.AsNoTracking()
                    join listing in db.MarketplaceListings.AsNoTracking() on enquiry.ListingId equals listing.Id
                    join buyer in db.Users.AsNoTracking() on enquiry.BuyerUserId equals buyer.Id
                    join seller in db.Users.AsNoTracking() on listing.SellerId equals seller.Id
                    where (!status.HasValue || enquiry.Status == status.Value) &&
                          (!listingId.HasValue || listing.Id == listingId.Value) &&
                          (!sellerId.HasValue || listing.SellerId == sellerId.Value)
                    orderby enquiry.SubmittedAtUtc descending
                    select new { enquiry, listing, buyer, seller };

        var rows = await query.Skip((page - 1) * pageSize).Take(pageSize + 1).ToListAsync(ct);

        int CountFor(EnquiryStatus s) => allStats.FirstOrDefault(x => x.Status == s)?.Count ?? 0;

        return InteractionServiceResult<AdminEnquiryQueueResponse>.Ok(new AdminEnquiryQueueResponse
        {
            Page = page,
            PageSize = pageSize,
            HasMore = rows.Count > pageSize,
            TotalCount = allStats.Sum(x => x.Count),
            SubmittedCount = CountFor(EnquiryStatus.Submitted),
            ContactedCount = CountFor(EnquiryStatus.Contacted),
            ClosedCount = CountFor(EnquiryStatus.Closed),
            SpamCount = CountFor(EnquiryStatus.Spam),
            Items = rows.Take(pageSize)
                .Select(r => ToEnquiryDto(r.enquiry, r.listing, r.buyer, r.seller, includeBuyerContact: true))
                .ToList()
        });
    }

    public async Task<InteractionServiceResult<EnquiryDto>> UpdateAdminEnquiryStatusAsync(
        Guid adminId,
        Guid enquiryId,
        UpdateEnquiryStatusRequest request,
        CancellationToken ct)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        if (!Enum.IsDefined(request.Status))
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status400BadRequest, "Valid enquiry status is required.");
        }

        var enquiry = await db.ListingEnquiries.FirstOrDefaultAsync(e => e.Id == enquiryId, ct);
        if (enquiry is null)
        {
            return InteractionServiceResult<EnquiryDto>.Fail(StatusCodes.Status404NotFound, "Enquiry not found.");
        }

        enquiry.Status = request.Status;
        enquiry.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var listing = await db.MarketplaceListings.AsNoTracking().FirstAsync(l => l.Id == enquiry.ListingId, ct);
        var buyer = await db.Users.AsNoTracking().FirstAsync(u => u.Id == enquiry.BuyerUserId, ct);
        var seller = await db.Users.AsNoTracking().FirstAsync(u => u.Id == listing.SellerId, ct);

        return InteractionServiceResult<EnquiryDto>.Ok(
            ToEnquiryDto(enquiry, listing, buyer, seller, includeBuyerContact: true));
    }

    private async Task<bool> IsActiveAdminAsync(Guid adminId, CancellationToken ct) =>
        await db.Users.AsNoTracking().AnyAsync(
            u => u.Id == adminId && u.Role == UserRole.Administrator && u.AccountStatus == AccountStatus.Active,
            ct);

    private static EnquiryDto ToEnquiryDto(
        ListingEnquiryEntity enquiry,
        MarketplaceListingEntity listing,
        UserEntity buyer,
        UserEntity seller,
        bool includeBuyerContact) => new()
        {
            Id = enquiry.Id,
            ListingId = listing.Id,
            ListingTitle = listing.Title,
            ListingLocality = listing.Locality,
            ListingDistrict = listing.District,
            ListingStatus = listing.Status,
            ListingSaleStatus = listing.SaleStatus,
            BuyerUserId = buyer.Id,
            BuyerName = buyer.FullName,
            BuyerPhone = includeBuyerContact ? buyer.PhoneNumber : null,
            BuyerEmail = includeBuyerContact ? buyer.Email : null,
            SellerId = seller.Id,
            SellerName = seller.FullName,
            OfferedPriceTotal = enquiry.OfferedPriceTotal,
            Message = enquiry.Message,
            Status = enquiry.Status,
            ShareContact = enquiry.ShareContact,
            SubmittedAtUtc = enquiry.SubmittedAtUtc,
            UpdatedAtUtc = enquiry.UpdatedAtUtc
        };
}
