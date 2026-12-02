using Greenart.Api.Contracts.Requests;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Sellers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Greenart.Api.Tests;

public sealed class SellerServiceTests
{
    private static (SellerService Service, GreenartDbContext Db) CreateHarness()
    {
        var services = new ServiceCollection();
        var dbName = $"greenart_seller_test_{Guid.NewGuid():N}";
        services.AddDbContext<GreenartDbContext>(o => o.UseInMemoryDatabase(dbName));
        var sp = services.BuildServiceProvider();
        var db = sp.GetRequiredService<GreenartDbContext>();
        return (new SellerService(db), db);
    }

    private static async Task<UserEntity> SeedUserAsync(
        GreenartDbContext db,
        UserRole role = UserRole.Customer,
        string email = "customer@greenart.test")
    {
        var user = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = email,
            FullName = role == UserRole.Administrator ? "Admin Reviewer" : "Karthik Seller",
            PhoneNumber = "+91 9876543210",
            GoogleSubjectId = $"local:{Guid.NewGuid():N}",
            Role = role,
            AccountStatus = AccountStatus.Active,
            CreatedAtUtc = DateTime.UtcNow,
            IsEmailVerified = true
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task CustomerLifecycle_ApplyRejectResubmitApproveSuspend_WorksEndToEnd()
    {
        var (service, db) = CreateHarness();
        var customer = await SeedUserAsync(db, UserRole.Customer, "seller1@greenart.test");
        var admin = await SeedUserAsync(db, UserRole.Administrator, "admin@greenart.test");

        // 1. Initial status is NotApplied
        var initial = await service.GetMyStatusAsync(customer.Id, CancellationToken.None);
        Assert.True(initial.IsSuccess);
        Assert.Equal(SellerStatus.NotApplied, initial.Data!.Status);

        // 2. Customer applies
        var applyResult = await service.ApplyAsync(customer.Id, new SellerApplicationRequest
        {
            ApplicantName = "Karthik Seller",
            SellerType = SellerType.IndividualOwner,
            ContactInformation = "+91 9876543210",
            OperatingDistrict = "Erode",
            OperatingLocality = "Perundurai",
            BusinessDetails = "Ancestral agricultural land owner",
            DeclaresAccuracy = true
        }, CancellationToken.None);

        Assert.True(applyResult.IsSuccess);
        Assert.Equal(201, applyResult.StatusCode);
        Assert.Equal(SellerStatus.PendingReview, applyResult.Data!.Status);
        var appId = applyResult.Data.Application!.Id;

        // 3. Duplicate application while PendingReview is rejected (409)
        var dupApply = await service.ApplyAsync(customer.Id, new SellerApplicationRequest
        {
            ApplicantName = "Karthik Seller",
            SellerType = SellerType.IndividualOwner,
            ContactInformation = "+91 9876543210",
            OperatingDistrict = "Erode",
            DeclaresAccuracy = true
        }, CancellationToken.None);
        Assert.False(dupApply.IsSuccess);
        Assert.Equal(409, dupApply.StatusCode);

        // 4. Admin rejects with feedback
        var rejectResult = await service.ReviewAsync(admin.Id, appId, new ReviewSellerApplicationRequest
        {
            Decision = SellerStatus.Rejected,
            ApplicantFeedback = "Please upload clear patta/chitta survey details.",
            Version = 1
        }, CancellationToken.None);
        Assert.True(rejectResult.IsSuccess);
        Assert.Equal(SellerStatus.Rejected, rejectResult.Data!.Status);
        Assert.Equal("Please upload clear patta/chitta survey details.", rejectResult.Data.Application!.ApplicantFeedback);

        // 5. Customer corrects and resubmits
        var correctResult = await service.CorrectAsync(customer.Id, new SellerApplicationRequest
        {
            ApplicantName = "Karthik Seller",
            SellerType = SellerType.IndividualOwner,
            ContactInformation = "+91 9876543210",
            OperatingDistrict = "Erode",
            OperatingLocality = "Perundurai",
            BusinessDetails = "Patta No. 412 verified",
            DeclaresAccuracy = true,
            Version = rejectResult.Data.Application.Version
        }, CancellationToken.None);
        Assert.True(correctResult.IsSuccess);
        Assert.Equal(SellerStatus.PendingReview, correctResult.Data!.Status);

        // 6. Admin approves
        var approveResult = await service.ReviewAsync(admin.Id, appId, new ReviewSellerApplicationRequest
        {
            Decision = SellerStatus.Approved,
            ReviewNotes = "Verified",
            Version = correctResult.Data.Application!.Version
        }, CancellationToken.None);
        Assert.True(approveResult.IsSuccess);
        Assert.Equal(SellerStatus.Approved, approveResult.Data!.Status);

        var updatedUser = await db.Users.FindAsync(customer.Id);
        Assert.True(updatedUser!.IsSellerVerified);

        // 7. Admin suspends approved seller
        var suspendResult = await service.SuspendAsync(admin.Id, customer.Id, new SuspendSellerRequest
        {
            Reason = "Document mismatch reported."
        }, CancellationToken.None);
        Assert.True(suspendResult.IsSuccess);
        Assert.Equal(SellerStatus.Suspended, suspendResult.Data!.Status);

        var suspendedUser = await db.Users.FindAsync(customer.Id);
        Assert.False(suspendedUser!.IsSellerVerified);
    }

    [Fact]
    public async Task SelfApproval_IsBlockedWithForbidden()
    {
        var (service, db) = CreateHarness();
        var adminUser = await SeedUserAsync(db, UserRole.Administrator, "selfadmin@greenart.test");

        var applyResult = await service.ApplyAsync(adminUser.Id, new SellerApplicationRequest
        {
            ApplicantName = "Self Admin",
            SellerType = SellerType.LicensedAgent,
            ContactInformation = "+91 9000000000",
            OperatingDistrict = "Coimbatore",
            AuthorisationInformation = "RERA-TN-12345",
            DeclaresAccuracy = true
        }, CancellationToken.None);
        Assert.True(applyResult.IsSuccess);

        var reviewResult = await service.ReviewAsync(adminUser.Id, applyResult.Data!.Application!.Id, new ReviewSellerApplicationRequest
        {
            Decision = SellerStatus.Approved,
            Version = 1
        }, CancellationToken.None);

        Assert.False(reviewResult.IsSuccess);
        Assert.Equal(403, reviewResult.StatusCode);
    }
}
