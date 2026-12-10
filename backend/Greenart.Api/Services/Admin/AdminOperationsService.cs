using Greenart.Api.Contracts.Requests;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Services.Admin;

public sealed record AdminServiceResult<T>(
    bool IsSuccess,
    int StatusCode,
    T? Data,
    string? ErrorMessage)
{
    public static AdminServiceResult<T> Ok(T data, int statusCode = StatusCodes.Status200OK) =>
        new(true, statusCode, data, null);

    public static AdminServiceResult<T> Fail(int statusCode, string errorMessage) =>
        new(false, statusCode, default, errorMessage);
}

public interface IAdminOperationsService
{
    Task<AdminServiceResult<AdminDashboardSummaryResponse>> GetDashboardSummaryAsync(Guid adminId, CancellationToken ct);
    Task<AdminServiceResult<PagedResponse<AdminUserItemDto>>> GetUsersAsync(
        Guid adminId, string? query, AccountStatus? status, UserRole? role, int page, int pageSize, CancellationToken ct);
    Task<AdminServiceResult<AdminUserItemDto>> UpdateUserStatusAsync(
        Guid adminId, Guid targetUserId, UpdateUserStatusRequest request, CancellationToken ct);
    Task<AdminServiceResult<PagedResponse<AdminAuditEntryDto>>> GetAuditLogAsync(
        Guid adminId, string? entityType, int page, int pageSize, CancellationToken ct);
}

public sealed class AdminOperationsService(
    GreenartDbContext db,
    IAdminSecurityAuditStore? securityAuditStore = null) : IAdminOperationsService
{
    public async Task<AdminServiceResult<AdminDashboardSummaryResponse>> GetDashboardSummaryAsync(Guid adminId, CancellationToken ct)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return AdminServiceResult<AdminDashboardSummaryResponse>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        var totalCustomers = await db.Users.AsNoTracking().CountAsync(u => u.Role == UserRole.Customer, ct);
        var activeCustomers = await db.Users.AsNoTracking().CountAsync(u => u.Role == UserRole.Customer && u.AccountStatus == AccountStatus.Active, ct);
        var verifiedSellers = await db.SellerProfiles.AsNoTracking().CountAsync(p => p.Status == SellerStatus.Approved, ct);
        var pendingSellers = await db.SellerProfiles.AsNoTracking().CountAsync(p => p.Status == SellerStatus.PendingReview, ct);
        var suspendedSellers = await db.SellerProfiles.AsNoTracking().CountAsync(p => p.Status == SellerStatus.Suspended, ct);

        var totalProperties = await db.MarketplaceListings.AsNoTracking().CountAsync(ct);
        var publishedProperties = await db.MarketplaceListings.AsNoTracking().CountAsync(
            l => l.Status == ListingStatus.Active && l.SaleStatus == ListingSaleStatus.Available, ct);
        var pendingProperties = await db.MarketplaceListings.AsNoTracking().CountAsync(l => l.Status == ListingStatus.PendingReview, ct);
        var rejectedProperties = await db.MarketplaceListings.AsNoTracking().CountAsync(l => l.Status == ListingStatus.Rejected, ct);
        var soldProperties = await db.MarketplaceListings.AsNoTracking().CountAsync(
            l => l.Status == ListingStatus.Sold || l.SaleStatus == ListingSaleStatus.Sold, ct);

        var totalEnquiries = await db.ListingEnquiries.AsNoTracking().CountAsync(ct);
        var openEnquiries = await db.ListingEnquiries.AsNoTracking().CountAsync(e => e.Status == EnquiryStatus.Submitted, ct);

        var categoryDist = await db.MarketplaceListings.AsNoTracking()
            .GroupBy(l => l.LandUsage)
            .Select(g => new DistributionItemDto { Label = g.Key.ToString(), Count = g.Count() })
            .ToListAsync(ct);

        var districtDist = await db.MarketplaceListings.AsNoTracking()
            .GroupBy(l => l.District)
            .Select(g => new DistributionItemDto { Label = g.Key, Count = g.Count() })
            .OrderByDescending(d => d.Count)
            .Take(8)
            .ToListAsync(ct);

        var statusDist = await db.MarketplaceListings.AsNoTracking()
            .GroupBy(l => l.Status)
            .Select(g => new DistributionItemDto { Label = g.Key.ToString(), Count = g.Count() })
            .ToListAsync(ct);

        var recentCustomers = await db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Customer)
            .OrderByDescending(u => u.CreatedAtUtc)
            .Take(5)
            .Select(u => new RecentCustomerDto
            {
                Id = u.Id,
                FullName = u.FullName,
                Email = u.Email,
                AccountStatus = u.AccountStatus,
                IsSellerVerified = u.IsSellerVerified,
                CreatedAtUtc = u.CreatedAtUtc
            })
            .ToListAsync(ct);

        var recentSellers = await (
            from profile in db.SellerProfiles.AsNoTracking()
            join app in db.SellerApplications.AsNoTracking() on profile.CurrentApplicationId equals app.Id
            orderby app.SubmittedAtUtc descending
            select new SellerApplicationQueueItemDto
            {
                Id = app.Id,
                UserId = app.UserId,
                ApplicantName = app.Details.ApplicantName,
                SellerType = app.Details.SellerType,
                SubmittedAtUtc = app.SubmittedAtUtc,
                Status = profile.Status,
                Version = app.Version
            }
        ).Take(5).ToListAsync(ct);

        var recentProperties = await db.MarketplaceListings.AsNoTracking()
            .OrderByDescending(l => l.CreatedAtUtc)
            .Take(5)
            .Select(l => new RecentPropertySummaryDto
            {
                Id = l.Id,
                Title = l.Title,
                Locality = l.Locality,
                District = l.District,
                Status = l.Status,
                AskingPriceTotal = l.AskingPriceTotal,
                CreatedAtUtc = l.CreatedAtUtc
            })
            .ToListAsync(ct);

        var recentEnquiries = await (
            from e in db.ListingEnquiries.AsNoTracking()
            join l in db.MarketplaceListings.AsNoTracking() on e.ListingId equals l.Id
            join b in db.Users.AsNoTracking() on e.BuyerUserId equals b.Id
            orderby e.SubmittedAtUtc descending
            select new RecentEnquirySummaryDto
            {
                Id = e.Id,
                ListingTitle = l.Title,
                BuyerName = b.FullName,
                Status = e.Status,
                SubmittedAtUtc = e.SubmittedAtUtc
            }
        ).Take(5).ToListAsync(ct);

        return AdminServiceResult<AdminDashboardSummaryResponse>.Ok(new AdminDashboardSummaryResponse
        {
            TotalCustomers = totalCustomers,
            ActiveCustomers = activeCustomers,
            VerifiedSellers = verifiedSellers,
            PendingSellerApplications = pendingSellers,
            SuspendedSellers = suspendedSellers,
            TotalProperties = totalProperties,
            PublishedProperties = publishedProperties,
            PendingPropertyApprovals = pendingProperties,
            RejectedProperties = rejectedProperties,
            SoldProperties = soldProperties,
            TotalEnquiries = totalEnquiries,
            OpenEnquiries = openEnquiries,
            CategoryDistribution = categoryDist,
            DistrictDistribution = districtDist,
            StatusDistribution = statusDist,
            RecentCustomers = recentCustomers,
            RecentSellerApplications = recentSellers,
            RecentProperties = recentProperties,
            RecentEnquiries = recentEnquiries
        });
    }

    public async Task<AdminServiceResult<PagedResponse<AdminUserItemDto>>> GetUsersAsync(
        Guid adminId,
        string? query,
        AccountStatus? status,
        UserRole? role,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return AdminServiceResult<PagedResponse<AdminUserItemDto>>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var usersQuery = db.Users.AsNoTracking();
        if (status.HasValue)
        {
            usersQuery = usersQuery.Where(u => u.AccountStatus == status.Value);
        }
        if (role.HasValue)
        {
            usersQuery = usersQuery.Where(u => u.Role == role.Value);
        }
        if (!string.IsNullOrWhiteSpace(query))
        {
            var q = query.Trim().ToLower();
            usersQuery = usersQuery.Where(u =>
                u.FullName.ToLower().Contains(q) ||
                u.Email.ToLower().Contains(q) ||
                u.Id.ToString().ToLower().Contains(q));
        }

        var rows = await usersQuery
            .OrderByDescending(u => u.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize + 1)
            .ToListAsync(ct);

        var pageRows = rows.Take(pageSize).ToList();
        var userIds = pageRows.Select(u => u.Id).ToList();

        var propertyCounts = await db.MarketplaceListings.AsNoTracking()
            .Where(l => userIds.Contains(l.SellerId))
            .GroupBy(l => l.SellerId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        var enquiryCounts = await db.ListingEnquiries.AsNoTracking()
            .Where(e => userIds.Contains(e.BuyerUserId))
            .GroupBy(e => e.BuyerUserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        return AdminServiceResult<PagedResponse<AdminUserItemDto>>.Ok(new PagedResponse<AdminUserItemDto>
        {
            Page = page,
            PageSize = pageSize,
            HasMore = rows.Count > pageSize,
            Items = pageRows.Select(u => new AdminUserItemDto
            {
                Id = u.Id,
                Email = u.Email,
                FullName = u.FullName,
                PhoneNumber = u.PhoneNumber,
                Role = u.Role,
                AccountStatus = u.AccountStatus,
                IsEmailVerified = u.IsEmailVerified,
                IsSellerVerified = u.IsSellerVerified,
                SellerType = u.SellerType,
                CreatedAtUtc = u.CreatedAtUtc,
                LastLoginAtUtc = u.LastLoginAtUtc,
                HasPassword = !string.IsNullOrEmpty(u.PasswordHash),
                HasGoogleAuth = !u.GoogleSubjectId.StartsWith("local:", StringComparison.OrdinalIgnoreCase),
                PropertyCount = propertyCounts.GetValueOrDefault(u.Id),
                EnquiryCount = enquiryCounts.GetValueOrDefault(u.Id)
            }).ToList()
        });
    }

    public async Task<AdminServiceResult<AdminUserItemDto>> UpdateUserStatusAsync(
        Guid adminId,
        Guid targetUserId,
        UpdateUserStatusRequest request,
        CancellationToken ct)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return AdminServiceResult<AdminUserItemDto>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        if (adminId == targetUserId)
        {
            return AdminServiceResult<AdminUserItemDto>.Fail(StatusCodes.Status400BadRequest, "Administrators cannot disable or suspend their own account.");
        }

        if (!Enum.IsDefined(request.AccountStatus))
        {
            return AdminServiceResult<AdminUserItemDto>.Fail(StatusCodes.Status400BadRequest, "Choose a supported account status.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
        {
            return AdminServiceResult<AdminUserItemDto>.Fail(StatusCodes.Status400BadRequest, "A reason (1 to 1000 characters) is required for account status changes.");
        }

        var target = await db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, ct);
        if (target is null)
        {
            return AdminServiceResult<AdminUserItemDto>.Fail(StatusCodes.Status404NotFound, "Customer account not found.");
        }

        if (target.Role == UserRole.Administrator)
        {
            return AdminServiceResult<AdminUserItemDto>.Fail(StatusCodes.Status403Forbidden, "Cannot modify another administrator account from customer management.");
        }

        target.AccountStatus = request.AccountStatus;

        // Revoke active refresh tokens immediately when disabling or suspending an account.
        if (request.AccountStatus != AccountStatus.Active)
        {
            var now = DateTime.UtcNow;
            var activeTokens = await db.UserRefreshTokens
                .Where(t => t.UserId == targetUserId && t.RevokedAtUtc == null)
                .ToListAsync(ct);
            foreach (var token in activeTokens)
            {
                token.RevokedAtUtc = now;
            }
        }

        await db.SaveChangesAsync(ct);

        securityAuditStore?.Record(
            "UserAccountStatusChanged",
            $"Account status updated to {target.AccountStatus}: {request.Reason.Trim()}",
            actorUserId: adminId,
            entityId: targetUserId);

        var propCount = await db.MarketplaceListings.AsNoTracking().CountAsync(l => l.SellerId == targetUserId, ct);
        var enqCount = await db.ListingEnquiries.AsNoTracking().CountAsync(e => e.BuyerUserId == targetUserId, ct);

        return AdminServiceResult<AdminUserItemDto>.Ok(new AdminUserItemDto
        {
            Id = target.Id,
            Email = target.Email,
            FullName = target.FullName,
            PhoneNumber = target.PhoneNumber,
            Role = target.Role,
            AccountStatus = target.AccountStatus,
            IsEmailVerified = target.IsEmailVerified,
            IsSellerVerified = target.IsSellerVerified,
            SellerType = target.SellerType,
            CreatedAtUtc = target.CreatedAtUtc,
            LastLoginAtUtc = target.LastLoginAtUtc,
            HasPassword = !string.IsNullOrEmpty(target.PasswordHash),
            HasGoogleAuth = !target.GoogleSubjectId.StartsWith("local:", StringComparison.OrdinalIgnoreCase),
            PropertyCount = propCount,
            EnquiryCount = enqCount
        });
    }

    public async Task<AdminServiceResult<PagedResponse<AdminAuditEntryDto>>> GetAuditLogAsync(
        Guid adminId,
        string? entityType,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        if (!await IsActiveAdminAsync(adminId, ct))
        {
            return AdminServiceResult<PagedResponse<AdminAuditEntryDto>>.Fail(StatusCodes.Status403Forbidden, "Active administrator privileges are required.");
        }

        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var entries = new List<AdminAuditEntryDto>();

        if (string.IsNullOrWhiteSpace(entityType) || entityType.Equals("Security", StringComparison.OrdinalIgnoreCase))
        {
            if (securityAuditStore is not null)
            {
                entries.AddRange(securityAuditStore.GetRecent(100));
            }
        }

        if (string.IsNullOrWhiteSpace(entityType) || entityType.Equals("Property", StringComparison.OrdinalIgnoreCase))
        {
            var modChanges = await db.ListingModerationChanges.AsNoTracking()
                .OrderByDescending(m => m.CreatedAtUtc)
                .Take(100)
                .ToListAsync(ct);
            entries.AddRange(modChanges.Select(m => new AdminAuditEntryDto
            {
                Id = $"mod-{m.Id}",
                TimestampUtc = m.CreatedAtUtc,
                ActorUserId = m.ActorUserId,
                Action = $"Property{m.NewStatus}",
                EntityType = "Property",
                EntityId = m.ListingId,
                PreviousStatus = m.PreviousStatus.ToString(),
                NewStatus = m.NewStatus.ToString(),
                Detail = m.Reason ?? m.Notes
            }));
        }

        if (string.IsNullOrWhiteSpace(entityType) || entityType.Equals("Seller", StringComparison.OrdinalIgnoreCase))
        {
            var sellerApps = await db.SellerApplications.AsNoTracking()
                .OrderByDescending(a => a.UpdatedAtUtc)
                .Take(100)
                .ToListAsync(ct);
            entries.AddRange(sellerApps.Select(a => new AdminAuditEntryDto
            {
                Id = $"seller-{a.Id}-v{a.Version}",
                TimestampUtc = a.ReviewedAtUtc ?? a.UpdatedAtUtc,
                ActorUserId = a.ReviewedByUserId ?? a.UserId,
                Action = $"Seller{a.Status}",
                EntityType = "Seller",
                EntityId = a.Id,
                PreviousStatus = null,
                NewStatus = a.Status.ToString(),
                Detail = a.ApplicantFeedback ?? a.ReviewNotes ?? $"{a.Details.ApplicantName} ({a.Details.OperatingDistrict})"
            }));
        }

        if (string.IsNullOrWhiteSpace(entityType) || entityType.Equals("Enquiry", StringComparison.OrdinalIgnoreCase))
        {
            var enquiries = await db.ListingEnquiries.AsNoTracking()
                .OrderByDescending(e => e.UpdatedAtUtc)
                .Take(100)
                .ToListAsync(ct);
            entries.AddRange(enquiries.Select(e => new AdminAuditEntryDto
            {
                Id = $"enq-{e.Id}",
                TimestampUtc = e.UpdatedAtUtc,
                ActorUserId = e.BuyerUserId,
                Action = $"Enquiry{e.Status}",
                EntityType = "Enquiry",
                EntityId = e.Id,
                PreviousStatus = null,
                NewStatus = e.Status.ToString(),
                Detail = $"Listing {e.ListingId}"
            }));
        }

        var ordered = entries.OrderByDescending(e => e.TimestampUtc).ToList();
        var slice = ordered.Skip((page - 1) * pageSize).Take(pageSize + 1).ToList();

        return AdminServiceResult<PagedResponse<AdminAuditEntryDto>>.Ok(new PagedResponse<AdminAuditEntryDto>
        {
            Page = page,
            PageSize = pageSize,
            HasMore = slice.Count > pageSize,
            Items = slice.Take(pageSize).ToList()
        });
    }

    private async Task<bool> IsActiveAdminAsync(Guid adminId, CancellationToken ct) =>
        await db.Users.AsNoTracking().AnyAsync(
            u => u.Id == adminId && u.Role == UserRole.Administrator && u.AccountStatus == AccountStatus.Active,
            ct);
}
