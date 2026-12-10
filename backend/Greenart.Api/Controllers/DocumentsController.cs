using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Data;
using Greenart.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DocumentsController(GreenartDbContext db, TimeProvider clock) : ControllerBase
{
    private const int MaxBytes = 8 * 1024 * 1024;
    private const int PageSize = 50;
    private static readonly HashSet<string> Types =
        ["PattaChitta", "RegisteredSaleDeed", "FMBPlan", "EncumbranceCertificate", "SurveyReport", "Other"];

    [HttpGet("documents")]
    [Authorize(Policy = "CustomerPolicy")]
    public Task<PagedResponse<TitleDocumentSummary>> Mine([FromQuery, Range(1, 10000)] int page = 1,
        CancellationToken ct = default) => ListAsync(db.TitleDocuments.Where(row => row.UserId == UserId), page, ct);

    [HttpGet("admin/documents")]
    [Authorize(Policy = "AdministratorPolicy")]
    public Task<PagedResponse<TitleDocumentSummary>> List([FromQuery, Range(1, 10000)] int page = 1,
        CancellationToken ct = default) => ListAsync(db.TitleDocuments, page, ct);

    [HttpGet("admin/documents/summary")]
    [Authorize(Policy = "AdministratorPolicy")]
    public async Task<IActionResult> CountPending(CancellationToken ct) =>
        Ok(new { pending = await db.TitleDocuments.CountAsync(row => row.Status == "Pending", ct) });

    [HttpPost("documents")]
    [Authorize(Policy = "CustomerPolicy")]
    [EnableRateLimiting("AuthRateLimit")]
    [RequestSizeLimit(MaxBytes + 65536)]
    public async Task<IActionResult> Upload([FromForm] TitleDocumentUpload form, CancellationToken ct)
    {
        var file = form.File;
        if (file.Length is <= 0 or > MaxBytes)
            return BadRequest(new { error = "Choose a PDF of up to 8 MB." });

        var type = form.DocumentType.Trim();
        if (!Types.Contains(type))
            return BadRequest(new { error = "Choose a supported document type." });

        var name = Path.GetFileName(file.FileName.Replace('\\', '/'));
        if (name.Length is 0 or > 180 || name.Any(char.IsControl) ||
            !name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Use a valid PDF file name of up to 180 characters." });

        await using var stream = new MemoryStream((int)file.Length);
        await file.CopyToAsync(stream, ct);
        var bytes = stream.ToArray();
        if (!bytes.AsSpan().StartsWith("%PDF-"u8))
            return BadRequest(new { error = "The selected file is not a PDF." });

        var row = new TitleVaultDocument
        {
            Id = Guid.NewGuid(), UserId = UserId, FileName = name, DocumentType = type,
            Content = bytes, FileSizeBytes = bytes.Length,
            FileChecksumSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
            SurveyNumber = form.SurveyNumber?.Trim(), Locality = form.Locality?.Trim(), District = form.District?.Trim(),
            SubmittedAt = clock.GetUtcNow()
        };
        db.TitleDocuments.Add(row);
        await db.SaveChangesAsync(ct);
        var result = await Summaries(db.TitleDocuments.Where(doc => doc.Id == row.Id)).SingleAsync(ct);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpGet("documents/{id:guid}/file")]
    [Authorize(Policy = "CustomerPolicy")]
    public Task<IActionResult> DownloadMine(Guid id, CancellationToken ct) =>
        DownloadAsync(db.TitleDocuments.Where(row => row.Id == id && row.UserId == UserId), ct);

    [HttpGet("admin/documents/{id:guid}/file")]
    [Authorize(Policy = "AdministratorPolicy")]
    public Task<IActionResult> DownloadForReview(Guid id, CancellationToken ct) =>
        DownloadAsync(db.TitleDocuments.Where(row => row.Id == id), ct);

    [HttpPatch("admin/documents/{id:guid}/review")]
    [Authorize(Policy = "AdministratorPolicy")]
    public async Task<IActionResult> Review(Guid id, ReviewTitleDocument request, CancellationToken ct)
    {
        if (request.Decision is not ("Verified" or "Rejected") ||
            (request.Decision == "Rejected" && string.IsNullOrWhiteSpace(request.Notes)))
            return BadRequest(new { error = "Choose a review decision and include a reason for rejection." });

        var reviewed = await db.TitleDocuments.Where(row => row.Id == id && row.Status == "Pending")
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Status, request.Decision)
                .SetProperty(row => row.ReviewNotes, request.Notes == null ? null : request.Notes.Trim())
                .SetProperty(row => row.ReviewedById, UserId)
                .SetProperty(row => row.ReviewedAt, clock.GetUtcNow()), ct);
        if (reviewed == 0)
            return await db.TitleDocuments.AnyAsync(row => row.Id == id, ct)
                ? Conflict(new { error = "This document has already been reviewed." })
                : NotFound();

        return Ok(await Summaries(db.TitleDocuments.Where(row => row.Id == id)).SingleAsync(ct));
    }

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);

    private async Task<PagedResponse<TitleDocumentSummary>> ListAsync(IQueryable<TitleVaultDocument> query,
        int page, CancellationToken ct)
    {
        var window = query.OrderByDescending(row => row.SubmittedAt).ThenBy(row => row.Id)
            .Skip((page - 1) * PageSize).Take(PageSize + 1);
        var rows = await Summaries(window).ToListAsync(ct);
        return new PagedResponse<TitleDocumentSummary>
        {
            Page = page, PageSize = PageSize, HasMore = rows.Count > PageSize,
            Items = rows.OrderByDescending(row => row.SubmittedAt).ThenBy(row => row.Id).Take(PageSize).ToList()
        };
    }

    private IQueryable<TitleDocumentSummary> Summaries(IQueryable<TitleVaultDocument> query) =>
        from row in query.AsNoTracking()
        join owner in db.Users.AsNoTracking() on row.UserId equals owner.Id
        join reviewer in db.Users.AsNoTracking() on row.ReviewedById equals reviewer.Id into reviewers
        from reviewer in reviewers.DefaultIfEmpty()
        select new TitleDocumentSummary(row.Id, row.UserId, owner.FullName, row.FileName, row.FileSizeBytes,
            row.FileChecksumSha256, row.DocumentType, row.Status, row.SurveyNumber, row.Locality, row.District,
            row.ReviewNotes, reviewer == null ? null : reviewer.FullName, row.SubmittedAt, row.ReviewedAt);

    private async Task<IActionResult> DownloadAsync(IQueryable<TitleVaultDocument> query, CancellationToken ct)
    {
        var file = await query.AsNoTracking().Select(row => new { row.FileName, row.Content }).SingleOrDefaultAsync(ct);
        if (file is null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Content, "application/pdf", file.FileName);
    }
}

public sealed class TitleDocumentUpload
{
    [Required] public IFormFile File { get; set; } = null!;
    [Required, StringLength(40)] public string DocumentType { get; set; } = "";
    [StringLength(100)] public string? SurveyNumber { get; set; }
    [StringLength(150)] public string? Locality { get; set; }
    [StringLength(100)] public string? District { get; set; }
}

public sealed record ReviewTitleDocument([Required, StringLength(16)] string Decision, [StringLength(1000)] string? Notes);
public sealed record TitleDocumentSummary(Guid Id, Guid UserId, string UploaderName, string FileName,
    int FileSizeBytes, string FileChecksumSha256, string DocumentType, string Status, string? SurveyNumber,
    string? Locality, string? District, string? ReviewNotes, string? ReviewedBy, DateTimeOffset SubmittedAt,
    DateTimeOffset? ReviewedAt);
