using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Greenart.Api.Services.Location;
using Greenart.Api.Services.Properties;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Controllers;

public record GpsFix(Guid Id, [property: System.Text.Json.Serialization.JsonRequired] double Latitude, [property: System.Text.Json.Serialization.JsonRequired] double Longitude, double Accuracy,
    DateTimeOffset CapturedAt, DateTimeOffset ReadingAt, int OffsetMinutes, bool? Mocked);
public record EvidenceDecision(string Status, string? Comments);
public record GpsRules(double Preferred = 20, double Maximum = 50, int Seconds = 15, double Tolerance = 100)
{
    internal bool Valid(GpsFix f, DateTimeOffset now) =>
        f.Id != Guid.Empty && f.Latitude is >= -90 and <= 90 && f.Longitude is >= -180 and <= 180 &&
        f.Accuracy > 0 && f.Accuracy <= Maximum && f.OffsetMinutes is >= -840 and <= 840 &&
        f.CapturedAt >= f.ReadingAt && (f.CapturedAt-f.ReadingAt).TotalSeconds <= Seconds &&
        (now-f.CapturedAt).TotalSeconds is >= -60 and <= 3600;
}

[ApiController, Route("api/v1/properties/{listingId:guid}/gps")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GpsController(GreenartDbContext db, IPropertyService properties,
    ILocationService locations, IConfiguration configuration, IAuthorizationService authorization) : ControllerBase
{
    private Guid Actor => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var id) ? id : Guid.Empty;
    private readonly GpsRules rules = configuration.GetSection("GpsCamera").Get<GpsRules>() ?? new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim Decoders = new(2);

    [HttpGet("settings"), Authorize(Policy="CustomerPolicy")]
    public IActionResult Settings() => Ok(rules);

    [HttpPost("preview"), Authorize(Policy="CustomerPolicy")]
    public Task<IActionResult> Preview(Guid listingId, GpsFix fix, CancellationToken ct) =>
        Process(listingId, fix, null, ct);

    [HttpPost, Authorize(Policy="CustomerPolicy"), RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> Upload(Guid listingId, IFormFile file, [FromForm] string metadata, CancellationToken ct)
    {
        if (file.Length is <= 0 or > 10485760 || file.ContentType != "image/jpeg" || metadata.Length > 2048)
            return BadRequest(new { error = "Use a JPEG up to 10 MB." });
        GpsFix? fix;
        try { fix = JsonSerializer.Deserialize<GpsFix>(metadata, Json); }
        catch (JsonException) { return BadRequest(); }
        return fix == null ? BadRequest() : await Process(listingId, fix, file, ct);
    }

    private async Task<IActionResult> Process(Guid listingId, GpsFix fix, IFormFile? file, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (!rules.Valid(fix, now)) return BadRequest(new { error = "Invalid or expired GPS reading. Retake the photo." });
        var listing = await db.MarketplaceListings.SingleOrDefaultAsync(x => x.Id == listingId, ct);
        if (listing == null || listing.SellerId != Actor || Actor == Guid.Empty) return Forbid();
        if (!PropertyService.CanEditListingMedia(listing.Status)) return Conflict();
        var e = new GpsEvidence {
            Id = fix.Id, ListingId = listingId, SellerId = Actor, Latitude = fix.Latitude, Longitude = fix.Longitude,
            SelectedLatitude = listing.Coordinates.Latitude, SelectedLongitude = listing.Coordinates.Longitude,
            Accuracy = fix.Accuracy, CapturedAt = fix.CapturedAt.UtcDateTime, ReadingAt = fix.ReadingAt.UtcDateTime,
            ReceivedAt = now, OffsetMinutes = fix.OffsetMinutes, Mocked = fix.Mocked,
            Quality = fix.Accuracy <= rules.Preferred ? "Preferred" : "Acceptable"
        };
        e.Distance = PropertyService.HaversineMeters(e.Latitude,e.Longitude,e.SelectedLatitude,e.SelectedLongitude);
        if (!double.IsFinite(e.Distance)) return BadRequest();
        e.Mismatch = e.Distance > rules.Tolerance;
        var location = await locations.ResolveAsync(e.Latitude,e.Longitude,cancellationToken:ct);
        e.Address = location.FormattedAddress;
        e.Locality = location.Locality;
        e.District = location.District;
        e.State = location.State;
        var lines = GpsImage.Lines(e);
        if (file == null) return Ok(new { lines, e.Distance, e.Mismatch, e.Address });
        using var stream = new MemoryStream();
        await file.CopyToAsync(stream,ct);
        e.Original = stream.ToArray();
        e.Hash = Convert.ToHexString(SHA256.HashData(e.Original));
        var existing = await db.Evidence.Where(x => x.Id == e.Id || (x.ListingId == listingId && x.Hash == e.Hash && x.MediaId != null))
            .Select(x => new { x.Id,x.ListingId,x.MediaId,x.Hash }).FirstOrDefaultAsync(ct);
        if (existing != null)
            return existing.ListingId == listingId && existing.Hash == e.Hash && existing.MediaId != null
                ? Ok(new { id = existing.MediaId, listing.Version }) : Conflict();
        byte[] clean;
        await Decoders.WaitAsync(ct);
        try
        {
            using var image = GpsImage.Decode(e.Original);
            if (image == null) return BadRequest(new { error = "Invalid or unsupported camera image. Retake the photo." });
            clean = GpsImage.Encode(image);
            e.Watermarked = GpsImage.Stamp(image,lines);
        }
        finally { Decoders.Release(); }
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        var result = await properties.UploadMediaAsync(Actor,listingId,ListingMediaKind.Photo,"property.jpg","image/jpeg",clean,false,ct);
        if (!result.IsSuccess) return StatusCode(result.StatusCode,new { error = result.ErrorMessage });
        e.MediaId = result.Data!.Id;
        db.Evidence.Add(e);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" }) { return Conflict(); }
        if (transaction != null) await transaction.CommitAsync(ct);
        return Ok(new { id = e.MediaId, listing.Version });
    }

    [HttpGet, Authorize(Policy="AdministratorPolicy")]
    public async Task<IActionResult> List(Guid listingId, CancellationToken ct)
    {
        var rows = await db.Evidence.Where(e => e.ListingId == listingId && e.MediaId != null)
            .Select(e => new { e.Id,e.MediaId,e.Latitude,e.Longitude,e.Accuracy,e.SelectedLatitude,e.SelectedLongitude,
                e.Distance,e.Mismatch,e.Mocked,e.CapturedAt,e.ReadingAt,e.ReceivedAt,e.Quality,e.Address,e.Locality,e.District,e.State,
                history = db.EvidenceReviews.Where(r => r.EvidenceId == e.Id).OrderByDescending(r => r.ReviewedAt).ToList() })
            .ToListAsync(ct);
        return Ok(rows);
    }

    [HttpGet("{id:guid}/{variant}"), Authorize]
    public async Task<IActionResult> Photo(Guid listingId, Guid id, string variant, CancellationToken ct)
    {
        if (variant is not ("original" or "watermarked")) return NotFound();
        var admin = User.IsInRole("Administrator") && (await authorization.AuthorizeAsync(User,"AdministratorPolicy")).Succeeded;
        if (!admin && !(await authorization.AuthorizeAsync(User,"CustomerPolicy")).Succeeded) return Forbid();
        var bytes = await db.Evidence.Where(e => e.ListingId == listingId && e.Id == id && e.MediaId != null &&
            (admin || (e.SellerId == Actor && db.MarketplaceListings.Any(l => l.Id == listingId && l.SellerId == Actor))))
            .Select(e => variant == "original" ? e.Original : e.Watermarked).SingleOrDefaultAsync(ct);
        Response.Headers.XContentTypeOptions = "nosniff";
        return bytes == null ? NotFound() : File(bytes,"image/jpeg");
    }

    [HttpPost("{id:guid}/reviews"), Authorize(Policy="AdministratorPolicy")]
    public async Task<IActionResult> Review(Guid listingId, Guid id, EvidenceDecision decision, CancellationToken ct)
    {
        if (Actor == Guid.Empty || decision.Status is not ("Accepted" or "Replacement" or "Flagged" or "Rejected") ||
            decision.Comments?.Length > 2000) return BadRequest();
        if (!await db.Evidence.AnyAsync(e => e.ListingId == listingId && e.Id == id && e.MediaId != null,ct)) return NotFound();
        var review = new GpsReview { Id = Guid.NewGuid(), EvidenceId = id, ReviewerId = Actor,
            ReviewedAt = DateTime.UtcNow, Comments = decision.Comments?.Trim(), Status = decision.Status };
        db.EvidenceReviews.Add(review);
        await db.SaveChangesAsync(ct);
        return Ok(review);
    }
}
