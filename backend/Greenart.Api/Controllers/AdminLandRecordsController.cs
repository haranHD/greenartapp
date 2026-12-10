using System.ComponentModel.DataAnnotations;
using Greenart.Api.Contracts.Responses;
using Greenart.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1/admin/land-records")]
[Authorize(Policy = "AdministratorPolicy")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminLandRecordsController(GreenartDbContext db) : ControllerBase
{
    private const int PageSize = 50;

    [HttpGet]
    public async Task<PagedResponse<ArchivedLandRecord>> List(
        [FromQuery, Range(1, 10000)] int page = 1,
        [FromQuery, StringLength(150)] string? q = null,
        CancellationToken ct = default)
    {
        var search = (q ?? "").Trim();
        var pattern = "%" + search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        var rows = await db.Database.SqlQuery<ArchivedLandRecord>($"""
            SELECT id AS "Id", locality AS "Locality", district AS "District", land_usage AS "LandUsage",
                   source_category AS "SourceCategory", verification_status AS "VerificationStatus",
                   normalized_rate_per_cent AS "RatePerCent", observation_date AS "ObservationDate",
                   is_synthetic AS "IsSynthetic"
            FROM public.land_price_records
            WHERE locality ILIKE {pattern} OR district ILIKE {pattern}
            ORDER BY observation_date DESC, id
            OFFSET {(page - 1) * PageSize} LIMIT {PageSize + 1}
            """).ToListAsync(ct);

        return new PagedResponse<ArchivedLandRecord>
        {
            Page = page, PageSize = PageSize, HasMore = rows.Count > PageSize, Items = rows.Take(PageSize).ToList()
        };
    }
}

public sealed record ArchivedLandRecord(Guid Id, string Locality, string District, string LandUsage,
    string SourceCategory, string VerificationStatus, decimal RatePerCent, DateTimeOffset ObservationDate,
    bool IsSynthetic);
