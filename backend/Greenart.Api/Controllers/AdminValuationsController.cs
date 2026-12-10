using System.ComponentModel.DataAnnotations;
using Greenart.Api.Configuration;
using Greenart.Api.Data;
using Greenart.Api.Services.Valuation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Controllers;

[ApiController]
[Route("api/v1/admin/valuations")]
[Authorize(Policy = "AdministratorPolicy")]
public sealed class AdminValuationsController(GreenartDbContext db, TimeProvider time, ValuationRefreshOptions options)
    : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery, StringLength(100)] string? q,
        [FromQuery, StringLength(100)] string? district, [FromQuery, StringLength(32)] string? category,
        [FromQuery, Range(1, 10000)] int page = 1, CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        var now = time.GetUtcNow();
        var (_, month) = MonthlyValuationBudget.BudgetPeriod(now);
        var result = await db.Database.SqlQuery<ValuationSummary>($"""
            SELECT
              (SELECT count(*) FROM public.valuation_cache WHERE valuation_id IS NOT NULL) AS "Locations",
              (SELECT count(*) FROM public.valuation_current_categories) AS "CurrentRecords",
              (SELECT count(*) FROM public.valuation_snapshots) AS "Snapshots",
              (SELECT count(*) FROM public.valuation_category_history) -
                (SELECT count(*) FROM public.valuation_current_categories) AS "HistoricalRecords",
              (SELECT count(*) FROM public.valuation_cache c WHERE c.next_refresh_utc <= {now}
                 AND NOT EXISTS (SELECT 1 FROM public.valuation_research_attempts a
                     WHERE a.location_key = c.location_key AND a.due_utc = c.next_refresh_utc)) AS "Due",
              (SELECT coalesce(sum(cache_hits), 0)::bigint FROM public.valuation_cache) AS "CacheHits",
              (SELECT max(created_utc) FROM public.valuation_snapshots) AS "LastResearchUtc",
              count(*) FILTER (WHERE due_utc IS NOT NULL AND status = 'Succeeded') AS "SuccessfulRefreshes",
              count(*) FILTER (WHERE due_utc IS NOT NULL AND (status = 'Failed' OR
                  (status = 'Reserved' AND started_utc <= {now.AddMinutes(-5)}))) AS "FailedRefreshes",
              coalesce(sum(ai_calls), 0)::bigint AS "AiCalls",
              coalesce(sum(input_tokens), 0)::bigint AS "InputTokens",
              coalesce(sum(output_tokens), 0)::bigint AS "OutputTokens",
              coalesce(sum(tavily_calls), 0)::bigint AS "TavilyCalls",
              coalesce(sum(estimated_cost_usd), 0) AS "EstimatedCostUsd",
              coalesce(sum(greatest(reserved_cost_usd, estimated_cost_usd)) FILTER (WHERE due_utc IS NOT NULL), 0)
                  AS "CommittedRefreshUsd"
            FROM public.valuation_research_attempts WHERE started_utc >= {month}
            """).SingleAsync(cancellationToken);

        var rows = await db.Database.SqlQuery<ValuationMarketRow>($"""
            SELECT c.location_key AS "LocationKey", c.valuation_id AS "ValuationId",
                   c.locality AS "Locality", c.district AS "District", c.category AS "Category",
                   c.central_per_cent AS "CentralPerCent", c.low_per_cent AS "LowPerCent", c.high_per_cent AS "HighPerCent",
                   c.confidence AS "Confidence", c.evidence_type AS "EvidenceType", c.evidence_scope AS "EvidenceScope",
                   c.comparable_count AS "ComparableCount", c.research_date AS "ResearchDate",
                   c.created_utc AS "CreatedUtc", c.expires_utc AS "ExpiresUtc", c.next_refresh_utc AS "NextRefreshUtc",
                   c.research_provider AS "Provider", c.model AS "Model", c.attribution AS "Attribution",
                   CASE WHEN last_job.status = 'Reserved' AND last_job.started_utc <= {now.AddMinutes(-5)}
                        THEN 'Interrupted' ELSE last_job.status END AS "RefreshStatus",
                   round((c.central_per_cent / nullif(m.central_per_cent, 0) - 1) * 100, 2) AS "MonthlyChangePercent",
                   round((c.central_per_cent / nullif(y.central_per_cent, 0) - 1) * 100, 2) AS "YearlyChangePercent"
            FROM (
                SELECT * FROM public.valuation_current_categories
                WHERE ({q ?? ""} = '' OR strpos(lower(concat_ws(' ', locality, taluk, district, state)), lower({q ?? ""})) > 0)
                  AND ({district ?? ""} = '' OR lower(district) = lower({district ?? ""}))
                  AND ({category ?? ""} = '' OR lower(category) = lower({category ?? ""}))
                ORDER BY created_utc DESC, location_key, category
                LIMIT 26 OFFSET {(page - 1) * 25}
            ) c
            LEFT JOIN LATERAL (
                SELECT a.status, a.started_utc FROM public.valuation_research_attempts a
                WHERE a.location_key = c.location_key AND a.due_utc IS NOT NULL
                ORDER BY a.started_utc DESC LIMIT 1
            ) last_job ON true
            LEFT JOIN LATERAL (
                SELECT h.central_per_cent FROM public.valuation_category_history h
                WHERE h.location_key = c.location_key AND h.category = c.category
                  AND h.evidence_type IS NOT DISTINCT FROM c.evidence_type
                  AND h.evidence_scope IS NOT DISTINCT FROM c.evidence_scope
                  AND h.evidence_type IS NOT NULL
                  AND h.created_utc < c.created_utc
                  AND abs(extract(epoch FROM (h.created_utc - (c.created_utc - interval '1 month')))) <= 1296000
                ORDER BY abs(extract(epoch FROM (h.created_utc - (c.created_utc - interval '1 month')))),
                         h.created_utc DESC, h.valuation_id DESC LIMIT 1
            ) m ON true
            LEFT JOIN LATERAL (
                SELECT h.central_per_cent FROM public.valuation_category_history h
                WHERE h.location_key = c.location_key AND h.category = c.category
                  AND h.evidence_type IS NOT DISTINCT FROM c.evidence_type
                  AND h.evidence_scope IS NOT DISTINCT FROM c.evidence_scope
                  AND h.evidence_type IS NOT NULL
                  AND h.created_utc < c.created_utc
                  AND abs(extract(epoch FROM (h.created_utc - (c.created_utc - interval '1 year')))) <= 3888000
                ORDER BY abs(extract(epoch FROM (h.created_utc - (c.created_utc - interval '1 year')))),
                         h.created_utc DESC, h.valuation_id DESC LIMIT 1
            ) y ON true
            ORDER BY c.created_utc DESC, c.location_key, c.category
            """).ToListAsync(cancellationToken);
        return Ok(new
        {
            summary = result, items = rows.Take(25), hasMore = rows.Count > 25,
            remainingEstimatedRefreshUsd = Math.Max(0, options.MonthlyBudget - result.CommittedRefreshUsd)
        });
    }

    [HttpGet("history")]
    public async Task<IActionResult> History(
        [FromQuery, Required, StringLength(200)] string locationKey,
        [FromQuery, Required, StringLength(32)] string category,
        [FromQuery, Range(1, 10000)] int page = 1, CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "no-store";
        var rows = await db.Database.SqlQuery<ValuationMarketRow>($"""
            SELECT location_key AS "LocationKey", valuation_id AS "ValuationId",
                   locality AS "Locality", district AS "District", category AS "Category",
                   central_per_cent AS "CentralPerCent", low_per_cent AS "LowPerCent", high_per_cent AS "HighPerCent",
                   confidence AS "Confidence", evidence_type AS "EvidenceType", evidence_scope AS "EvidenceScope",
                   comparable_count AS "ComparableCount", research_date AS "ResearchDate",
                   created_utc AS "CreatedUtc", expires_utc AS "ExpiresUtc", next_refresh_utc AS "NextRefreshUtc",
                   research_provider AS "Provider", model AS "Model", attribution AS "Attribution",
                   NULL::text AS "RefreshStatus", NULL::numeric AS "MonthlyChangePercent", NULL::numeric AS "YearlyChangePercent"
            FROM public.valuation_category_history
            WHERE location_key = {locationKey} AND category = {category}
            ORDER BY created_utc DESC, valuation_id DESC LIMIT 26 OFFSET {(page - 1) * 25}
            """).ToListAsync(cancellationToken);
        return Ok(new { items = rows.Take(25), hasMore = rows.Count > 25 });
    }
}

public sealed class ValuationSummary
{
    public long Locations { get; set; }
    public long CurrentRecords { get; set; }
    public long Snapshots { get; set; }
    public long HistoricalRecords { get; set; }
    public long Due { get; set; }
    public long CacheHits { get; set; }
    public DateTimeOffset? LastResearchUtc { get; set; }
    public long SuccessfulRefreshes { get; set; }
    public long FailedRefreshes { get; set; }
    public long AiCalls { get; set; }
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public long TavilyCalls { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public decimal CommittedRefreshUsd { get; set; }
}

public sealed class ValuationMarketRow
{
    public string LocationKey { get; set; } = "";
    public Guid ValuationId { get; set; }
    public string? Locality { get; set; }
    public string? District { get; set; }
    public string Category { get; set; } = "";
    public decimal CentralPerCent { get; set; }
    public decimal? LowPerCent { get; set; }
    public decimal? HighPerCent { get; set; }
    public string? Confidence { get; set; }
    public string? EvidenceType { get; set; }
    public string? EvidenceScope { get; set; }
    public int? ComparableCount { get; set; }
    public string? ResearchDate { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset ExpiresUtc { get; set; }
    public DateTimeOffset NextRefreshUtc { get; set; }
    public string Provider { get; set; } = "";
    public string? Model { get; set; }
    public string Attribution { get; set; } = "[]";
    public string? RefreshStatus { get; set; }
    public decimal? MonthlyChangePercent { get; set; }
    public decimal? YearlyChangePercent { get; set; }
}
