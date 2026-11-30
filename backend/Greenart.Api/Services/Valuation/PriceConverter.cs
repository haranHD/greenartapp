using Greenart.Api.Contracts.Responses;

namespace Greenart.Api.Services.Valuation;

public static class PriceConverter
{
    public const decimal SqFtPerCent = 435.6m;
    public const decimal CentsPerAcre = 100m;

    private static readonly (string Label, decimal Cents)[] StandardExtents =
    [
        ("1 cent", 1m),
        ("2 cents", 2m),
        ("3 cents", 3m),
        ("5 cents", 5m),
        ("10 cents", 10m),
        ("20 cents", 20m),
        ("30 cents", 30m),
        ("50 cents", 50m),
        ("1 acre", 100m),
        ("2 acres", 200m),
        ("3 acres", 300m),
        ("5 acres", 500m)
    ];

    public static AreaRateDto ConvertFromPerCent(decimal pricePerCent)
    {
        var roundedPerCent = Math.Round(pricePerCent, 2, MidpointRounding.AwayFromZero);
        var perSqFt = Math.Round(pricePerCent / SqFtPerCent, 2, MidpointRounding.AwayFromZero);
        var perAcre = Math.Round(pricePerCent * CentsPerAcre, 2, MidpointRounding.AwayFromZero);

        return new AreaRateDto
        {
            PerCent = roundedPerCent,
            PerSqFt = perSqFt,
            PerAcre = perAcre
        };
    }

    public static List<ExtentValueDto> BuildExtentValues(
        decimal? lowPerCent,
        decimal? centralPerCent,
        decimal? highPerCent)
    {
        return StandardExtents.Select(ext => new ExtentValueDto
        {
            Label = ext.Label,
            ExtentInCents = ext.Cents,
            LowTotalInr = lowPerCent.HasValue ? Math.Round(lowPerCent.Value * ext.Cents, 2, MidpointRounding.AwayFromZero) : null,
            CentralTotalInr = centralPerCent.HasValue ? Math.Round(centralPerCent.Value * ext.Cents, 2, MidpointRounding.AwayFromZero) : null,
            HighTotalInr = highPerCent.HasValue ? Math.Round(highPerCent.Value * ext.Cents, 2, MidpointRounding.AwayFromZero) : null
        }).ToList();
    }
}
