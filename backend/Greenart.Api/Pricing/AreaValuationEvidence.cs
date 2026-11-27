using System.Text.Json;
using Greenart.Application.DTOs;
using Greenart.Application.MarketResearch;
using Greenart.Domain.Entities;
using Greenart.Domain.ValueObjects;

namespace Greenart.Api.Pricing;

internal sealed record AreaPriceEvidence(string Source, string Url, DateTime ObservationDateUtc,
    decimal OriginalPrice, decimal OriginalArea, string OriginalAreaUnit, decimal PerCent, double Latitude, double Longitude);

internal static class AreaValuationEvidence
{
    internal const string Methodology = "authorized-asking-median-v1";
    internal const string Basis = "AdvertisedAskingPrice";
    private const int MinimumObservations = 2;

    public static AreaPriceEvidence[] Extract(AreaMarketResearch job, GroundedResearchOutcome outcome,
        AuthorizedMarketSourceInput[] sources, DateTime now, int maxAgeDays)
    {
        if (outcome.Research.Status != "PassedEvidenceReview" || outcome.Review.Status != "PassedEvidenceReview" ||
            outcome.Research.GroundingStatus != "AuthorizedSourcesRetrieved") return [];
        var allowed = sources.ToDictionary(x => x.Url, StringComparer.Ordinal);
        var accepted = outcome.Review.AcceptedEvidenceIds.ToHashSet();
        var evidence = new List<AreaPriceEvidence>();
        foreach (var item in outcome.Research.Evidence.Where(x => x.Status == "EligibleAskingObservation" &&
                     x.RetrievalStatus == "Retrieved" && accepted.Contains(x.Id)).Take(8))
        {
            var o = item.Observation;
            if (o.SourceCategory != Basis || o.Currency != "INR" || o.LandCategory != (int)job.Category ||
                !allowed.TryGetValue(o.SourceUrl, out var registered) ||
                !string.Equals(o.SourceUrl, item.ResolvedUrl, StringComparison.Ordinal) ||
                (job.Location.Taluk != "" && !MarketEvidenceValidator.Text(o.LocationQuote)
                    .Contains(job.Location.Taluk, StringComparison.OrdinalIgnoreCase)) ||
                o.ObservationDate is not DateTime date || date.Date > now.Date || date.Date.AddDays(maxAgeDays + 1) <= now ||
                o.AskingPrice is <= 0 or > 1_000_000_000_000m || o.Latitude is not double lat ||
                o.Longitude is not double lon || !double.IsFinite(lat) || !double.IsFinite(lon) ||
                !TamilNaduGeoBounds.IsWithinTamilNadu(lat, lon) ||
                new GeoCoordinate(lat, lon).DistanceToMeters(new(job.Location.Latitude, job.Location.Longitude)) > job.RadiusMeters)
                continue;
            try
            {
                var area = MarketEvidenceValidator.AreaSqFt(o.Area, o.AreaUnit);
                var rate = Math.Round(o.AskingPrice * LandArea.SqFtPerCent / area, 2);
                if (rate is > 0 and <= 1_000_000_000_000m)
                    evidence.Add(new(registered.Name, registered.Url, DateTime.SpecifyKind(date.Date, DateTimeKind.Utc),
                        o.AskingPrice, o.Area, o.AreaUnit, rate, lat, lon));
            }
            catch (Exception e) when (e is ArgumentException or OverflowException or DivideByZeroException) { }
        }

        var distinct = evidence.DistinctBy(x => MarketEvidenceValidator.CanonicalUrl(x.Url))
            .DistinctBy(x => (x.Latitude, x.Longitude, x.OriginalPrice, x.PerCent)).OrderBy(x => x.PerCent).ToArray();
        return distinct.Length >= MinimumObservations ? distinct : [];
    }

    public static AreaPriceEvidence[] Read(AreaMarketResearch row) =>
        JsonSerializer.Deserialize<AreaPriceEvidence[]>(row.EvidenceJson) ?? [];

    public static decimal Median(AreaPriceEvidence[] ordered)
    {
        var middle = ordered.Length / 2;
        return ordered.Length % 2 == 1 ? ordered[middle].PerCent :
            Math.Round((ordered[middle - 1].PerCent + ordered[middle].PerCent) / 2m, 2);
    }
}
