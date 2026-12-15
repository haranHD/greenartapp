using Greenart.Api.Contracts.Requests;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Greenart.Api.Tests;

public sealed partial class PropertyServiceTests
{
    private static (PropertyService Service, GreenartDbContext Db) CreateHarness()
    {
        var services = new ServiceCollection();
        var dbName = $"greenart_property_test_{Guid.NewGuid():N}";
        services.AddDbContext<GreenartDbContext>(o => o.UseInMemoryDatabase(dbName));
        var sp = services.BuildServiceProvider();
        var db = sp.GetRequiredService<GreenartDbContext>();
        return (new PropertyService(db), db);
    }

    private static async Task<UserEntity> SeedSellerAsync(GreenartDbContext db, SellerStatus status)
    {
        var user = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = $"seller_{Guid.NewGuid():N}@greenart.test",
            FullName = "Erode Landowner",
            PhoneNumber = "+91 9876543210",
            GoogleSubjectId = $"local:{Guid.NewGuid():N}",
            Role = UserRole.Customer,
            AccountStatus = AccountStatus.Active,
            IsSellerVerified = status == SellerStatus.Approved,
            CreatedAtUtc = DateTime.UtcNow,
            IsEmailVerified = true
        };
        db.Users.Add(user);

        if (status != SellerStatus.NotApplied)
        {
            var app = new SellerApplicationEntity
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Status = status,
                Details = new SellerApplicationDetails
                {
                    ApplicantName = user.FullName,
                    SellerType = SellerType.IndividualOwner,
                    ContactInformation = "+91 9876543210",
                    OperatingDistrict = "Erode",
                    DeclaresAccuracy = true
                },
                SubmittedAtUtc = DateTime.UtcNow,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
            db.SellerApplications.Add(app);
            db.SellerProfiles.Add(new SellerProfileEntity
            {
                UserId = user.Id,
                CurrentApplicationId = app.Id,
                Status = status,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<UserEntity> SeedAdminAsync(GreenartDbContext db)
    {
        var admin = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = $"admin_{Guid.NewGuid():N}@greenart.test",
            FullName = "Admin Moderator",
            GoogleSubjectId = $"local:{Guid.NewGuid():N}",
            Role = UserRole.Administrator,
            AccountStatus = AccountStatus.Active,
            CreatedAtUtc = DateTime.UtcNow,
            IsEmailVerified = true
        };
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        return admin;
    }

    [Fact]
    public async Task UnapprovedSeller_CannotCreateDraft()
    {
        var (service, db) = CreateHarness();
        var pendingSeller = await SeedSellerAsync(db, SellerStatus.PendingReview);

        var result = await service.CreateDraftAsync(pendingSeller.Id, new PropertyUpsertRequest
        {
            Title = "10 Cents Residential Plot",
            Locality = "Perundurai",
            District = "Erode",
            Area = 10,
            AreaUnit = PropertyAreaUnit.Cents,
            AskingPriceTotal = 2500000m,
            Latitude = 11.2756,
            Longitude = 77.5872
        }, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(403, result.StatusCode);
    }

    [Fact]
    public async Task FullPropertyLifecycle_CreateUploadSubmitApprovePublishAndSold_WorksEndToEnd()
    {
        var (service, db) = CreateHarness();
        var seller = await SeedSellerAsync(db, SellerStatus.Approved);
        var admin = await SeedAdminAsync(db);

        // 1. Create Draft
        var create = await service.CreateDraftAsync(seller.Id, new PropertyUpsertRequest
        {
            Title = "10 Cents Residential Plot in Perundurai",
            Locality = "Perundurai",
            District = "Erode",
            LandUsage = LandUsage.Residential,
            Area = 10m,
            AreaUnit = PropertyAreaUnit.Cents,
            AskingPriceTotal = 2500000m,
            Latitude = 11.275612,
            Longitude = 77.587234,
            WaterAvailable = true
        }, CancellationToken.None);

        Assert.True(create.IsSuccess);
        Assert.Equal(201, create.StatusCode);
        Assert.Equal(ListingStatus.Draft, create.Data!.Status);
        Assert.Equal(4356.00m, create.Data.ExtentSqFt);
        Assert.Equal(250000.00m, create.Data.AskingRatePerCent);
        var listingId = create.Data.Id;

        // 2. Upload Photo (JPEG magic bytes) and Private Document (PDF magic bytes)
        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        var photo = await service.UploadMediaAsync(seller.Id, listingId, ListingMediaKind.Photo, "plot.jpg", "image/jpeg", jpegBytes, true, CancellationToken.None);
        Assert.True(photo.IsSuccess);
        Assert.True(photo.Data!.IsCover);

        var pdfBytes = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 };
        var doc = await service.UploadMediaAsync(seller.Id, listingId, ListingMediaKind.VerificationDocument, "patta.pdf", "application/pdf", pdfBytes, false, CancellationToken.None);
        Assert.True(doc.IsSuccess);

        // 3. Submit for Review
        var submit = await service.SubmitForReviewAsync(seller.Id, listingId, CancellationToken.None);
        Assert.True(submit.IsSuccess);
        Assert.Equal(ListingStatus.PendingReview, submit.Data!.Status);

        // 4. Pending listing is hidden from public browse & detail, and private doc is blocked
        var publicWhilePending = await service.BrowsePublicAsync(null, null, null, null, null, null, null, null, 1, 20, CancellationToken.None);
        Assert.Empty(publicWhilePending.Data!.Items);

        var docPublicAttempt = await service.GetMediaAsync(null, false, listingId, doc.Data!.Id, CancellationToken.None);
        Assert.False(docPublicAttempt.IsSuccess);
        Assert.Equal(403, docPublicAttempt.StatusCode);

        // 5. Admin Approves
        var approve = await service.ModerateAsync(admin.Id, listingId, new ModeratePropertyRequest
        {
            Decision = ListingStatus.Active,
            Notes = "Verified",
            Version = submit.Data.Version
        }, CancellationToken.None);
        Assert.True(approve.IsSuccess);
        Assert.Equal(ListingStatus.Active, approve.Data!.Listing.Status);

        // 6. Now visible publicly with approximate coords and ONLY photo (never private doc)
        var publicBrowse = await service.BrowsePublicAsync("Perundurai", LandUsage.Residential, null, null, null, null, null, null, 1, 20, CancellationToken.None);
        Assert.Single(publicBrowse.Data!.Items);
        var pub = publicBrowse.Data.Items[0];
        Assert.Equal(11.28, pub.ApproximateLatitude);
        Assert.Equal(77.59, pub.ApproximateLongitude);
        Assert.Single(pub.Photos);

        var mapSearch = await service.SearchMapAsync(11.275, 77.587, 10000, null, 1, 20, CancellationToken.None);
        Assert.Single(mapSearch.Data!.Items);

        // 7. Seller marks as Sold -> disappears from public browse
        var sold = await service.UpdateSaleStatusAsync(seller.Id, listingId, new UpdateSaleStatusRequest
        {
            SaleStatus = ListingSaleStatus.Sold,
            Version = approve.Data.Listing.Version
        }, CancellationToken.None);
        Assert.True(sold.IsSuccess);
        Assert.Equal(ListingStatus.Sold, sold.Data!.Status);

        var publicAfterSold = await service.BrowsePublicAsync(null, null, null, null, null, null, null, null, 1, 20, CancellationToken.None);
        Assert.Empty(publicAfterSold.Data!.Items);
    }
}
