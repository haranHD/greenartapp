using Greenart.Api.Services.Valuation;
using Xunit;

namespace Greenart.Api.Tests;

public sealed class PriceConverterTests
{
    [Fact]
    public void ConvertFromPerCent_UsesExact435Point6SqFtAnd100CentsPerAcre()
    {
        var rate = PriceConverter.ConvertFromPerCent(435600m);

        Assert.Equal(435600m, rate.PerCent);
        Assert.Equal(1000m, rate.PerSqFt);
        Assert.Equal(43560000m, rate.PerAcre);
    }

    [Fact]
    public void BuildExtentValues_ComputesAllTwelveRequiredExtents()
    {
        var extents = PriceConverter.BuildExtentValues(200000m, 250000m, 300000m);

        Assert.Equal(12, extents.Count);
        Assert.Equal("1 cent", extents[0].Label);
        Assert.Equal(250000m, extents[0].CentralTotalInr);

        var fiveAcres = extents.Single(e => e.Label == "5 acres");
        Assert.Equal(500m, fiveAcres.ExtentInCents);
        Assert.Equal(100000000m, fiveAcres.LowTotalInr);
        Assert.Equal(125000000m, fiveAcres.CentralTotalInr);
        Assert.Equal(150000000m, fiveAcres.HighTotalInr);
    }
}
