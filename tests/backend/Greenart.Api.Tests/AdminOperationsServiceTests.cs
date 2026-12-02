using Greenart.Api.Contracts.Requests;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using Xunit;

namespace Greenart.Api.Tests;

public sealed class AdminOperationsServiceTests
{
    private static (AdminOperationsService Service, GreenartDbContext Db) CreateHarness()
    {
        var services = new ServiceCollection();
        var dbName = $"greenart_admin_ops_test_{Guid.NewGuid():N}";
        services.AddDbContext<GreenartDbContext>(o => o.UseInMemoryDatabase(dbName));
        var sp = services.BuildServiceProvider();
        var db = sp.GetRequiredService<GreenartDbContext>();
        return (new AdminOperationsService(db), db);
    }

    [Fact]
    public async Task DashboardUsersAndAudit_WorkWithAccurateCountsAndSecurity()
    {
        var (service, db) = CreateHarness();
        var now = DateTime.UtcNow;

        var admin = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = "admin@greenart.test",
            FullName = "Super Admin",
            GoogleSubjectId = $"local:{Guid.NewGuid():N}",
            Role = UserRole.Administrator,
            AccountStatus = AccountStatus.Active,
            CreatedAtUtc = now
        };
        var customer = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = "cust@greenart.test",
            FullName = "Arun Customer",
            GoogleSubjectId = $"local:{Guid.NewGuid():N}",
            Role = UserRole.Customer,
            AccountStatus = AccountStatus.Active,
            IsSellerVerified = true,
            PasswordHash = "secret-hash",
            PasswordSalt = "secret-salt",
            CreatedAtUtc = now
        };
        db.Users.AddRange(admin, customer);
        db.UserRefreshTokens.Add(new UserRefreshTokenEntity
        {
            Id = Guid.NewGuid(),
            UserId = customer.Id,
            TokenHash = "tok-1",
            ExpiresAtUtc = now.AddDays(7),
            CreatedAtUtc = now
        });

        var sellerApp = new SellerApplicationEntity
        {
            Id = Guid.NewGuid(),
            UserId = customer.Id,
            Status = SellerStatus.Approved,
            Details = new SellerApplicationDetails
            {
                ApplicantName = customer.FullName,
                SellerType = SellerType.IndividualOwner,
                ContactInformation = "+91 9876543210",
                OperatingDistrict = "Erode",
                DeclaresAccuracy = true
            },
            SubmittedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.SellerApplications.Add(sellerApp);
        db.SellerProfiles.Add(new SellerProfileEntity
        {
            UserId = customer.Id,
            CurrentApplicationId = sellerApp.Id,
            Status = SellerStatus.Approved,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        });

        var listing = new MarketplaceListingEntity
        {
            Id = Guid.NewGuid(),
            Title = "10 Cents in Erode",
            Description = "Plot",
            SellerId = customer.Id,
            Locality = "Perundurai",
            District = "Erode",
            State = "Tamil Nadu",
            Location = new Point(77.58, 11.27) { SRID = 4326 },
            Coordinates = new ListingCoordinates { Latitude = 11.27, Longitude = 77.58 },
            LandUsage = LandUsage.Residential,
            EnteredArea = 10,
            EnteredAreaUnit = PropertyAreaUnit.Cents,
            ExtentCent = 10,
            ExtentSqFt = 4356,
            AskingPriceTotal = 2000000m,
            AskingRatePerCent = 200000m,
            AskingRatePerSqFt = 459.14m,
            Status = ListingStatus.Active,
            SaleStatus = ListingSaleStatus.Available,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.MarketplaceListings.Add(listing);
        db.ListingModerationChanges.Add(new ListingModerationChangeEntity
        {
            Id = Guid.NewGuid(),
            ListingId = listing.Id,
            ActorUserId = admin.Id,
            PreviousStatus = ListingStatus.PendingReview,
            NewStatus = ListingStatus.Active,
            ListingVersion = 2,
            Notes = "Approved",
            CreatedAtUtc = now
        });
        await db.SaveChangesAsync();

        // 1. Non-admin rejected
        var nonAdmin = await service.GetDashboardSummaryAsync(customer.Id, CancellationToken.None);
        Assert.False(nonAdmin.IsSuccess);
        Assert.Equal(403, nonAdmin.StatusCode);

        // 2. Dashboard summary
        var dash = await service.GetDashboardSummaryAsync(admin.Id, CancellationToken.None);
        Assert.True(dash.IsSuccess);
        Assert.Equal(1, dash.Data!.TotalCustomers);
        Assert.Equal(1, dash.Data.VerifiedSellers);
        Assert.Equal(1, dash.Data.PublishedProperties);

        // 3. Users list
        var users = await service.GetUsersAsync(admin.Id, "arun", null, null, 1, 25, CancellationToken.None);
        Assert.True(users.IsSuccess);
        Assert.Single(users.Data!.Items);
        Assert.Equal(1, users.Data.Items[0].PropertyCount);

        // 4. Self-disablement blocked
        var selfDisable = await service.UpdateUserStatusAsync(admin.Id, admin.Id, new UpdateUserStatusRequest
        {
            AccountStatus = AccountStatus.Suspended,
            Reason = "Test"
        }, CancellationToken.None);
        Assert.False(selfDisable.IsSuccess);
        Assert.Equal(400, selfDisable.StatusCode);

        // 5. Disable customer revokes refresh token
        var disable = await service.UpdateUserStatusAsync(admin.Id, customer.Id, new UpdateUserStatusRequest
        {
            AccountStatus = AccountStatus.Deactivated,
            Reason = "Policy violation"
        }, CancellationToken.None);
        Assert.True(disable.IsSuccess);
        Assert.Equal(AccountStatus.Deactivated, disable.Data!.AccountStatus);
        var token = await db.UserRefreshTokens.FirstAsync();
        Assert.NotNull(token.RevokedAtUtc);

        // 6. Audit log
        var audit = await service.GetAuditLogAsync(admin.Id, null, 1, 25, CancellationToken.None);
        Assert.True(audit.IsSuccess);
        Assert.True(audit.Data!.Items.Count >= 2);
    }
}
