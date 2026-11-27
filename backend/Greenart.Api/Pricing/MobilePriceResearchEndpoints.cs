using System.Security.Claims;
using Greenart.Application.DTOs;
using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;
using Greenart.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Pricing;

internal static class PricingAvailability
{
    public const string Message = "Market valuation is temporarily unavailable.";
}

public static partial class PriceResearchEndpoints
{
    private static void MapMobileResearch(WebApplication app) =>
        app.MapPost("/api/v1/pricing/research", GetMobilePricingAvailability)
            .RequireAuthorization("CustomerPolicy").RequireRateLimiting("IntegrationsRateLimit")
            .WithTags("Price research");

    private static async Task<IResult> GetMobilePricingAvailability(MobilePriceResearchRequest input,
        ClaimsPrincipal user, LandPriceDbContext db, CancellationToken ct)
    {
        if (!Guid.TryParse(Actor(user), out var userId)) return Results.Unauthorized();
        var account = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == userId, ct);
        // Existing Google accounts may predate the email-verification flag; Google login
        // already validates email_verified and binds this immutable subject server-side.
        var verifiedIdentity = account != null && (account.IsEmailVerified ||
            (!string.IsNullOrWhiteSpace(account.GoogleSubjectId) && !account.GoogleSubjectId.StartsWith("email:", StringComparison.OrdinalIgnoreCase)));
        if (account == null || account.AccountStatus != AccountStatus.Active || !verifiedIdentity)
            return Results.Json(new { error = "Sign in with an active, verified account to generate research." }, statusCode: 403);
        if (input.RequestId == Guid.Empty) return Results.BadRequest(new { error = "A request ID is required." });
        if (!double.IsFinite(input.Latitude) || !double.IsFinite(input.Longitude) || !TamilNaduGeoBounds.IsWithinTamilNadu(input.Latitude, input.Longitude))
            return Results.BadRequest(new { error = "Select a valid Tamil Nadu map point." });

        if (input.LiveValuation)
            return Results.Ok(new LiveMarketValuationResponse("NoLiveMarketData",
                new(input.Latitude, input.Longitude), input.Locality ?? "", input.District ?? "", null,
                PricingAvailability.Message, "ValuationDisabled"));

        return Results.Ok(new
        {
            range = (MarketPriceRangeDto?)null,
            researchId = (Guid?)null,
            status = "NoEstimate",
            cached = false,
            message = PricingAvailability.Message
        });
    }
}
