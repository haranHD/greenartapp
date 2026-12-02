using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Services.Sellers;

public sealed record SellerServiceResult<T>(
    bool IsSuccess,
    int StatusCode,
    T? Data,
    string? ErrorMessage)
{
    public static SellerServiceResult<T> Ok(T data, int statusCode = StatusCodes.Status200OK) =>
        new(true, statusCode, data, null);

    public static SellerServiceResult<T> Fail(int statusCode, string errorMessage) =>
        new(false, statusCode, default, errorMessage);
}

public interface ISellerService
{
    Task<SellerServiceResult<SellerStatusDto>> GetMyStatusAsync(Guid userId, CancellationToken ct);
    Task<SellerServiceResult<SellerStatusDto>> ApplyAsync(Guid userId, SellerApplicationRequest request, CancellationToken ct);
    Task<SellerServiceResult<SellerStatusDto>> CorrectAsync(Guid userId, SellerApplicationRequest request, CancellationToken ct);
    Task<SellerServiceResult<SellerApplicationQueueResponse>> GetQueueAsync(Guid adminId, SellerStatus? status, int page, int pageSize, CancellationToken ct);
    Task<SellerServiceResult<SellerApplicationDetailResponse>> GetApplicationDetailAsync(Guid adminId, Guid applicationId, CancellationToken ct);
    Task<SellerServiceResult<SellerStatusDto>> ReviewAsync(Guid adminId, Guid applicationId, ReviewSellerApplicationRequest request, CancellationToken ct);
    Task<SellerServiceResult<SellerStatusDto>> SuspendAsync(Guid adminId, Guid sellerUserId, SuspendSellerRequest request, CancellationToken ct);
    Task<SellerServiceResult<SellerStatusDto>> ReinstateAsync(Guid adminId, Guid sellerUserId, SuspendSellerRequest request, CancellationToken ct);
}

public sealed class SellerService(GreenartDbContext db) : ISellerService
{
    public async Task<SellerServiceResult<SellerStatusDto>> GetMyStatusAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.AccountStatus != AccountStatus.Active)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status403Forbidden, "Active customer account is required.");
        }

        var row = await (
            from profile in db.SellerProfiles.AsNoTracking()
            join application in db.SellerApplications.AsNoTracking()
                on profile.CurrentApplicationId equals application.Id
            where profile.UserId == userId
            select new { profile, application }
        ).SingleOrDefaultAsync(ct);

        return SellerServiceResult<SellerStatusDto>.Ok(ToStatus(row?.profile, row?.application));
    }

    public async Task<SellerServiceResult<SellerStatusDto>> ApplyAsync(Guid userId, SellerApplicationRequest request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.AccountStatus != AccountStatus.Active)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status403Forbidden, "Active customer account is required.");
        }

        var profile = await db.SellerProfiles.FindAsync([userId], ct);
        if (profile is not null && profile.Status != SellerStatus.Rejected)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "Your current seller status does not allow a new application.");
        }

        var details = ValidateDetails(request, user);
        if (details is null)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(
                StatusCodes.Status400BadRequest,
                "Provide a name, contact information, district, seller type, and accuracy declaration. Licensed agents must provide authorisation information.");
        }

        var now = DateTime.UtcNow;
        var application = new SellerApplicationEntity
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Details = details,
            Status = SellerStatus.PendingReview,
            SubmittedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Version = 1
        };

        db.SellerApplications.Add(application);

        if (profile is null)
        {
            profile = new SellerProfileEntity
            {
                UserId = userId,
                CurrentApplicationId = application.Id,
                Status = SellerStatus.PendingReview,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            db.SellerProfiles.Add(profile);
        }
        else
        {
            profile.CurrentApplicationId = application.Id;
            profile.Status = SellerStatus.PendingReview;
            profile.UpdatedAtUtc = now;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "Seller status has changed. Reload and try again.");
        }

        return SellerServiceResult<SellerStatusDto>.Ok(ToStatus(profile, application), StatusCodes.Status201Created);
    }

    public async Task<SellerServiceResult<SellerStatusDto>> CorrectAsync(Guid userId, SellerApplicationRequest request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.AccountStatus != AccountStatus.Active)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status403Forbidden, "Active customer account is required.");
        }

        var profile = await db.SellerProfiles.FindAsync([userId], ct);
        if (profile is null || profile.Status is not (SellerStatus.NeedsInformation or SellerStatus.Rejected))
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "This application is not awaiting corrections or resubmission.");
        }

        var application = await db.SellerApplications.FindAsync([profile.CurrentApplicationId], ct);
        if (application is null ||
            application.Status is not (SellerStatus.NeedsInformation or SellerStatus.Rejected) ||
            request.Version != application.Version)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "The application has changed. Reload before resubmitting.");
        }

        var details = ValidateDetails(request, user);
        if (details is null)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(
                StatusCodes.Status400BadRequest,
                "Provide a name, contact information, district, seller type, and accuracy declaration. Licensed agents must provide authorisation information.");
        }

        var now = DateTime.UtcNow;
        application.Details = details;
        application.Status = SellerStatus.PendingReview;
        application.ApplicantFeedback = null;
        application.ReviewNotes = null;
        application.ReviewedByUserId = null;
        application.ReviewedAtUtc = null;
        application.SubmittedAtUtc = now;
        application.UpdatedAtUtc = now;
        application.Version++;

        profile.Status = SellerStatus.PendingReview;
        profile.UpdatedAtUtc = now;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "The application has changed. Reload before resubmitting.");
        }

        return SellerServiceResult<SellerStatusDto>.Ok(ToStatus(profile, application));
    }

    public async Task<SellerServiceResult<SellerApplicationQueueResponse>> GetQueueAsync(
        Guid adminId,
        SellerStatus? status,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return SellerServiceResult<SellerApplicationQueueResponse>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        if (page is < 1 or > 10000 || pageSize is < 1 or > 100 || (status.HasValue && !Enum.IsDefined(status.Value)))
        {
            return SellerServiceResult<SellerApplicationQueueResponse>.Fail(StatusCodes.Status400BadRequest, "Invalid status or pagination.");
        }

        var query = from profile in db.SellerProfiles.AsNoTracking()
                    join application in db.SellerApplications.AsNoTracking()
                        on profile.CurrentApplicationId equals application.Id
                    where !status.HasValue || profile.Status == status.Value
                    orderby application.SubmittedAtUtc descending, application.Id
                    select new { profile, application };

        var rows = await query.Skip((page - 1) * pageSize).Take(pageSize + 1).ToListAsync(ct);

        return SellerServiceResult<SellerApplicationQueueResponse>.Ok(new SellerApplicationQueueResponse
        {
            Page = page,
            PageSize = pageSize,
            HasMore = rows.Count > pageSize,
            Items = rows.Take(pageSize).Select(r => new SellerApplicationQueueItemDto
            {
                Id = r.application.Id,
                UserId = r.application.UserId,
                ApplicantName = r.application.Details.ApplicantName,
                SellerType = r.application.Details.SellerType,
                SubmittedAtUtc = r.application.SubmittedAtUtc,
                Status = r.profile.Status,
                Version = r.application.Version
            }).ToList()
        });
    }

    public async Task<SellerServiceResult<SellerApplicationDetailResponse>> GetApplicationDetailAsync(
        Guid adminId,
        Guid applicationId,
        CancellationToken ct)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return SellerServiceResult<SellerApplicationDetailResponse>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        var application = await db.SellerApplications.AsNoTracking().FirstOrDefaultAsync(a => a.Id == applicationId, ct);
        if (application is null)
        {
            return SellerServiceResult<SellerApplicationDetailResponse>.Fail(StatusCodes.Status404NotFound, "Seller application not found.");
        }

        var profile = await db.SellerProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == application.UserId, ct);

        return SellerServiceResult<SellerApplicationDetailResponse>.Ok(new SellerApplicationDetailResponse
        {
            Application = ToApplicationDto(application),
            SellerStatus = profile?.Status,
            ReviewedByUserId = application.ReviewedByUserId,
            ReviewNotes = application.ReviewNotes,
            SuspensionReason = profile?.SuspensionReason
        });
    }

    public async Task<SellerServiceResult<SellerStatusDto>> ReviewAsync(
        Guid adminId,
        Guid applicationId,
        ReviewSellerApplicationRequest request,
        CancellationToken ct)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        var application = await db.SellerApplications.FindAsync([applicationId], ct);
        if (application is null)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status404NotFound, "Seller application not found.");
        }

        if (application.UserId == adminId)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status403Forbidden, "Administrators cannot review or approve their own seller application.");
        }

        var profile = await db.SellerProfiles.FindAsync([application.UserId], ct);
        if (application.Status != SellerStatus.PendingReview ||
            profile?.Status != SellerStatus.PendingReview ||
            profile.CurrentApplicationId != applicationId ||
            request.Version != application.Version)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "The application is no longer pending at this version.");
        }

        var feedback = Clean(request.ApplicantFeedback);
        var notes = Clean(request.ReviewNotes);
        if (request.Decision is not (SellerStatus.Approved or SellerStatus.Rejected or SellerStatus.NeedsInformation) ||
            feedback?.Length > 1000 ||
            notes?.Length > 2000 ||
            (feedback is null && request.Decision != SellerStatus.Approved))
        {
            return SellerServiceResult<SellerStatusDto>.Fail(
                StatusCodes.Status400BadRequest,
                "Provide a valid decision and feedback for rejection or correction requests.");
        }

        var seller = await db.Users.FirstOrDefaultAsync(u => u.Id == application.UserId, ct);
        if ((seller is null || seller.AccountStatus != AccountStatus.Active) && request.Decision == SellerStatus.Approved)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "Only an active account can be approved.");
        }

        var now = DateTime.UtcNow;
        application.Status = request.Decision;
        application.ReviewedByUserId = adminId;
        application.ReviewedAtUtc = now;
        application.ApplicantFeedback = feedback;
        application.ReviewNotes = notes;
        application.UpdatedAtUtc = now;
        application.Version++;

        profile.Status = request.Decision;
        profile.UpdatedAtUtc = now;
        if (request.Decision == SellerStatus.Approved)
        {
            profile.ApprovedAtUtc = now;
        }

        if (seller is not null)
        {
            seller.IsSellerVerified = request.Decision == SellerStatus.Approved;
            if (request.Decision == SellerStatus.Approved)
            {
                seller.SellerType = application.Details.SellerType;
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "The application has changed. Reload before reviewing.");
        }

        return SellerServiceResult<SellerStatusDto>.Ok(ToStatus(profile, application));
    }

    public async Task<SellerServiceResult<SellerStatusDto>> SuspendAsync(
        Guid adminId,
        Guid sellerUserId,
        SuspendSellerRequest request,
        CancellationToken ct)
    {
        if (adminId == sellerUserId || !await IsActiveAdminAsync(adminId, ct))
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        var reason = Clean(request.Reason);
        if (reason is null || reason.Length > 1000)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status400BadRequest, "A suspension reason of up to 1000 characters is required.");
        }

        var profile = await db.SellerProfiles.FindAsync([sellerUserId], ct);
        if (profile is null)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status404NotFound, "Seller profile not found.");
        }

        if (profile.Status != SellerStatus.Approved)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "Only an approved seller can be suspended.");
        }

        var seller = await db.Users.FindAsync([sellerUserId], ct);
        var application = await db.SellerApplications.FindAsync([profile.CurrentApplicationId], ct);

        var now = DateTime.UtcNow;
        profile.Status = SellerStatus.Suspended;
        profile.SuspensionReason = reason;
        profile.SuspendedAtUtc = now;
        profile.UpdatedAtUtc = now;

        if (seller is not null)
        {
            seller.IsSellerVerified = false;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "Seller status has changed. Reload and try again.");
        }

        return SellerServiceResult<SellerStatusDto>.Ok(ToStatus(profile, application));
    }

    public async Task<SellerServiceResult<SellerStatusDto>> ReinstateAsync(
        Guid adminId,
        Guid sellerUserId,
        SuspendSellerRequest request,
        CancellationToken ct)
    {
        if (adminId == sellerUserId || !await IsActiveAdminAsync(adminId, ct))
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        var reason = Clean(request.Reason);
        if (reason is null || reason.Length > 1000)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status400BadRequest, "A reinstatement reason of up to 1000 characters is required.");
        }

        var profile = await db.SellerProfiles.FindAsync([sellerUserId], ct);
        if (profile is null)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status404NotFound, "Seller profile not found.");
        }

        if (profile.Status != SellerStatus.Suspended)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "Only a suspended seller can be reinstated.");
        }

        var seller = await db.Users.FindAsync([sellerUserId], ct);
        if (seller is null || seller.AccountStatus != AccountStatus.Active)
        {
            return SellerServiceResult<SellerStatusDto>.Fail(StatusCodes.Status409Conflict, "Only an active customer account can be reinstated as a seller.");
        }

        var application = await db.SellerApplications.FindAsync([profile.CurrentApplicationId], ct);
        var now = DateTime.UtcNow;
        profile.Status = SellerStatus.Approved;
        profile.SuspensionReason = null;
        profile.SuspendedAtUtc = null;
        profile.ApprovedAtUtc ??= now;
        profile.UpdatedAtUtc = now;

        seller.IsSellerVerified = true;
        await db.SaveChangesAsync(ct);

        return SellerServiceResult<SellerStatusDto>.Ok(ToStatus(profile, application));
    }

    private async Task<bool> IsActiveAdminAsync(Guid adminId, CancellationToken ct) =>
        await db.Users.AsNoTracking().AnyAsync(
            u => u.Id == adminId && u.Role == UserRole.Administrator && u.AccountStatus == AccountStatus.Active,
            ct);

    private static SellerApplicationDetails? ValidateDetails(SellerApplicationRequest request, UserEntity user)
    {
        var name = Clean(request.ApplicantName) ?? Clean(user.FullName);
        var contact = Clean(request.ContactInformation) ?? Clean(user.PhoneNumber) ?? Clean(user.Email);
        var district = Clean(request.OperatingDistrict);
        var locality = Clean(request.OperatingLocality);
        var business = Clean(request.BusinessDetails);
        var authorisation = Clean(request.AuthorisationInformation);

        if (name is null || name.Length > 150 ||
            contact is null || contact.Length > 250 ||
            district is null || district.Length > 100 ||
            locality?.Length > 150 ||
            business?.Length > 1000 ||
            authorisation?.Length > 2000 ||
            !request.DeclaresAccuracy ||
            !Enum.IsDefined(request.SellerType) ||
            (request.SellerType == SellerType.LicensedAgent && authorisation is null))
        {
            return null;
        }

        return new SellerApplicationDetails
        {
            ApplicantName = name,
            SellerType = request.SellerType,
            ContactInformation = contact,
            OperatingDistrict = district,
            OperatingLocality = locality,
            BusinessDetails = business,
            AuthorisationInformation = authorisation,
            DeclaresAccuracy = request.DeclaresAccuracy
        };
    }

    private static string? Clean(string? input) => string.IsNullOrWhiteSpace(input) ? null : input.Trim();

    private static SellerApplicationDto ToApplicationDto(SellerApplicationEntity application) => new()
    {
        Id = application.Id,
        UserId = application.UserId,
        Details = application.Details,
        Status = application.Status,
        ApplicantFeedback = application.ApplicantFeedback,
        CreatedAtUtc = application.CreatedAtUtc,
        SubmittedAtUtc = application.SubmittedAtUtc,
        UpdatedAtUtc = application.UpdatedAtUtc,
        ReviewedAtUtc = application.ReviewedAtUtc,
        Version = application.Version
    };

    private static SellerStatusDto ToStatus(SellerProfileEntity? profile, SellerApplicationEntity? application) => new()
    {
        Status = profile?.Status ?? SellerStatus.NotApplied,
        Application = application is null ? null : ToApplicationDto(application),
        ApprovedAtUtc = profile?.ApprovedAtUtc,
        SuspendedAtUtc = profile?.SuspendedAtUtc,
        SuspensionReason = profile?.SuspensionReason
    };
}
