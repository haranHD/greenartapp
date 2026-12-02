using Greenart.Api.Contracts.Requests;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Marketplace;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using Xunit;

namespace Greenart.Api.Tests;

public sealed class MarketplaceInteractionServiceTests
{
    private static (MarketplaceInteractionService Service, GreenartDbContext Db) CreateHarness()
    {
        var services = new ServiceCollection();
        var dbName = $"greenart_interaction_test_{Guid.NewGuid():N}";
        services.AddDbContext<GreenartDbContext>(o => o.UseInMemoryDatabase(dbName));
        var sp = services.BuildServiceProvider();
        var db = sp.GetRequiredService<GreenartDbContext>();
        return (new MarketplaceInteractionService(db), db);
    }

    private static async Task<(UserEntity Seller, UserEntity Buyer, UserEntity OtherSeller, UserEntity Admin, MarketplaceListingEntity Listing)> SeedMarketplaceAsync(GreenartDbContext db)
    {
        var now = DateTime.UtcNow;
        var seller = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = "seller@greenart.test",
            FullName = "Approved Seller",
            PhoneNumber = "+91 9876500001",
            GoogleSubjectId = $"local:{Guid.NewGuid():N}",
            Role = UserRole.Customer,
            AccountStatus = AccountStatus.Active,
            IsSellerVerified = true,
            CreatedAtUtc = now
        };
        var buyer = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = "buyer@greenart.test",
            FullName = "Verified Buyer",
            PhoneNumber = "+91 9876500002",
            GoogleSubjectId = $"local:{Guid.NewGuid():N}",
            Role = UserRole.Customer,
            AccountStatus = AccountStatus.Active,
            CreatedAtUtc = now
        };
        var otherSeller = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = "other@greenart.test",
            FullName = "Other Seller",
            GoogleSubjectId = $"local:{Guid.NewGuid():N}",
            Role = UserRole.Customer,
            AccountStatus = AccountStatus.Active,
            CreatedAtUtc = now
        };
        var admin = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = "admin@greenart.test",
            FullName = "Admin User",
            GoogleSubjectId = $"local:{Guid.NewGuid():N}",
            Role = UserRole.Administrator,
            AccountStatus = AccountStatus.Active,
            CreatedAtUtc = now
        };
        db.Users.AddRange(seller, buyer, otherSeller, admin);

        var app = new SellerApplicationEntity
        {
            Id = Guid.NewGuid(),
            UserId = seller.Id,
            Status = SellerStatus.Approved,
            Details = new SellerApplicationDetails
            {
                ApplicantName = seller.FullName,
                SellerType = SellerType.IndividualOwner,
                ContactInformation = "+91 9876500001",
                OperatingDistrict = "Erode",
                DeclaresAccuracy = true
            },
            SubmittedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.SellerApplications.Add(app);
        db.SellerProfiles.Add(new SellerProfileEntity
        {
            UserId = seller.Id,
            CurrentApplicationId = app.Id,
            Status = SellerStatus.Approved,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });

        var listing = new MarketplaceListingEntity
        {
            Id = Guid.NewGuid(),
            Title = "15 Cents Plot in Erode",
            Description = "Clear title",
            SellerId = seller.Id,
            Locality = "Perundurai",
            District = "Erode",
            State = "Tamil Nadu",
            Location = new Point(77.58, 11.27) { SRID = 4326 },
            Coordinates = new ListingCoordinates { Latitude = 11.27, Longitude = 77.58 },
            LandUsage = LandUsage.Residential,
            EnteredArea = 15,
            EnteredAreaUnit = PropertyAreaUnit.Cents,
            ExtentCent = 15,
            ExtentSqFt = 6534,
            AskingPriceTotal = 3000000m,
            AskingRatePerCent = 200000m,
            AskingRatePerSqFt = 459.14m,
            Status = ListingStatus.Active,
            SaleStatus = ListingSaleStatus.Available,
            PublishedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.MarketplaceListings.Add(listing);
        await db.SaveChangesAsync();

        return (seller, buyer, otherSeller, admin, listing);
    }

    [Fact]
    public async Task Favourites_SaveDeduplicateListAndRemove_WorksEndToEnd()
    {
        var (service, db) = CreateHarness();
        var (_, buyer, _, _, listing) = await SeedMarketplaceAsync(db);

        var add1 = await service.AddFavouriteAsync(buyer.Id, listing.Id, CancellationToken.None);
        Assert.True(add1.IsSuccess);
        Assert.Equal(201, add1.StatusCode);

        var add2 = await service.AddFavouriteAsync(buyer.Id, listing.Id, CancellationToken.None);
        Assert.True(add2.IsSuccess);
        Assert.Equal(200, add2.StatusCode);

        var list = await service.GetMyFavouritesAsync(buyer.Id, CancellationToken.None);
        Assert.Single(list.Data!);
        Assert.True(list.Data![0].IsAvailable);

        var remove = await service.RemoveFavouriteAsync(buyer.Id, listing.Id, CancellationToken.None);
        Assert.True(remove.IsSuccess);

        var listAfter = await service.GetMyFavouritesAsync(buyer.Id, CancellationToken.None);
        Assert.Empty(listAfter.Data!);
    }

    [Fact]
    public async Task Enquiries_CreateDeduplicateSellerUpdateBuyerHistoryAndAuthIsolation_WorksEndToEnd()
    {
        var (service, db) = CreateHarness();
        var (seller, buyer, otherSeller, admin, listing) = await SeedMarketplaceAsync(db);

        // Self-enquiry blocked
        var selfEnq = await service.CreateEnquiryAsync(seller.Id, listing.Id, new CreateEnquiryRequest
        {
            Message = "Self test"
        }, CancellationToken.None);
        Assert.False(selfEnq.IsSuccess);
        Assert.Equal(400, selfEnq.StatusCode);

        // Valid buyer enquiry
        var create = await service.CreateEnquiryAsync(buyer.Id, listing.Id, new CreateEnquiryRequest
        {
            Message = "Interested in inspecting the plot this weekend.",
            OfferedPriceTotal = 2850000m,
            ShareContact = true
        }, CancellationToken.None);
        Assert.True(create.IsSuccess);
        Assert.Equal(201, create.StatusCode);
        Assert.Equal(EnquiryStatus.Submitted, create.Data!.Status);
        var enquiryId = create.Data.Id;

        // Duplicate blocked
        var dup = await service.CreateEnquiryAsync(buyer.Id, listing.Id, new CreateEnquiryRequest
        {
            Message = "Interested in inspecting the plot this weekend."
        }, CancellationToken.None);
        Assert.False(dup.IsSuccess);
        Assert.Equal(409, dup.StatusCode);

        // Seller sees enquiry; otherSeller does not
        var sellerQueue = await service.GetSellerEnquiriesAsync(seller.Id, null, null, CancellationToken.None);
        Assert.Single(sellerQueue.Data!);
        Assert.Equal("+91 9876500002", sellerQueue.Data![0].BuyerPhone);

        var otherQueue = await service.GetSellerEnquiriesAsync(otherSeller.Id, null, null, CancellationToken.None);
        Assert.Empty(otherQueue.Data!);

        // Other seller cannot update enquiry
        var forbiddenUpdate = await service.UpdateSellerEnquiryStatusAsync(otherSeller.Id, enquiryId, new UpdateEnquiryStatusRequest
        {
            Status = EnquiryStatus.Closed
        }, CancellationToken.None);
        Assert.False(forbiddenUpdate.IsSuccess);
        Assert.Equal(403, forbiddenUpdate.StatusCode);

        // Owning seller updates to Contacted
        var update = await service.UpdateSellerEnquiryStatusAsync(seller.Id, enquiryId, new UpdateEnquiryStatusRequest
        {
            Status = EnquiryStatus.Contacted
        }, CancellationToken.None);
        Assert.True(update.IsSuccess);
        Assert.Equal(EnquiryStatus.Contacted, update.Data!.Status);

        // Buyer sees updated status in their enquiry history
        var buyerHistory = await service.GetBuyerEnquiriesAsync(buyer.Id, CancellationToken.None);
        Assert.Single(buyerHistory.Data!);
        Assert.Equal(EnquiryStatus.Contacted, buyerHistory.Data![0].Status);

        // Admin queue & stats
        var adminQueue = await service.GetAdminEnquiriesAsync(admin.Id, null, null, null, 1, 20, CancellationToken.None);
        Assert.True(adminQueue.IsSuccess);
        Assert.Equal(1, adminQueue.Data!.TotalCount);
        Assert.Equal(1, adminQueue.Data.ContactedCount);

        // Sold listing blocks new enquiries
        listing.SaleStatus = ListingSaleStatus.Sold;
        listing.Status = ListingStatus.Sold;
        await db.SaveChangesAsync();

        var soldEnq = await service.CreateEnquiryAsync(otherSeller.Id, listing.Id, new CreateEnquiryRequest
        {
            Message = "Can I buy this?"
        }, CancellationToken.None);
        Assert.False(soldEnq.IsSuccess);
        Assert.Equal(409, soldEnq.StatusCode);
    }
}
