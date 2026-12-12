using Greenart.Api.Data;
using Greenart.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Services.Payments;

public static class PremiumEntitlements
{
    public static IQueryable<PremiumSubscription> Active(GreenartDbContext db, DateTimeOffset now) =>
        db.PremiumSubscriptions.Where(row => !row.Superseded && row.StartsAt <= now && row.ExpiresAt > now &&
            (row.State == "Active" || row.State == "Grace" || row.State == "Cancelled"));

    public static Task<DateTimeOffset?> ExpiryAsync(GreenartDbContext db, Guid user, DateTimeOffset now, CancellationToken ct) =>
        Active(db, now).Where(row => row.UserId == user).MaxAsync(row => row.ExpiresAt, ct);
}
