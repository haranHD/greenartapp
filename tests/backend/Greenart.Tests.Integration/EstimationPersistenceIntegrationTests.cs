using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Application.Estimation;
using Greenart.Domain.Entities;
using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;
using Greenart.Infrastructure.Repositories;
using Xunit;

namespace Greenart.Tests.Integration;

public class EstimationPersistenceIntegrationTests
{
    private readonly ILandPriceRepository _repository = new CoimbatorePilotRepository();

    [Fact]
    public async Task KannampalayamPilot_IsExcludedFromLiveValuation()
    {
        var engine = new EstimationEngine(_repository);

        var request = new CalculateEstimateRequest(
            Latitude: 11.0012,
            Longitude: 77.0874,
            LandUsage: LandUsageType.Residential,
            RadiusMeters: 1000.0,
            TargetArea: 4.0m,
            TargetAreaUnit: AreaUnit.Cent
        );

        var response = await engine.EstimateMarketPriceAsync(request);

        var unavailable = Assert.IsType<EstimateInsufficientDataResponse>(response);
        Assert.Equal("NoLiveMarketData", unavailable.Status);
        Assert.Equal(0, unavailable.ComparableRecordsFound);
        Assert.Null(unavailable.GovernmentGuidelineReference);
        Assert.Null(unavailable.AskingPriceReference);
    }

    [Fact]
    public async Task PilotHub_OnlyNewVerifiedDeedIsUsed()
    {
        // Add one independently referenced deed to Kannampalayam
        var repo = new CoimbatorePilotRepository();
        var thirdDeed = new LandPriceRecord(
            id: Guid.NewGuid(),
            country: "India",
            state: "Tamil Nadu",
            district: "Coimbatore",
            taluk: "Sulur",
            locality: "Kannampalayam",
            streetOrLandmark: "SF 145 Main Road",
            surveyNumber: "SF 145/2",
            coordinates: new GeoCoordinate(11.0018, 77.0872),
            landUsage: LandUsageType.Residential,
            area: new LandArea(4.0m, AreaUnit.Cent),
            originalPrice: 4200000m, // 1,050,000 INR/cent
            sourceCategory: SourceCategory.VerifiedTransaction,
            sourceReference: "SRO Sulur Doc 2150/2024",
            observationDate: DateTime.UtcNow.AddMonths(-4),
            verificationStatus: VerificationStatus.Verified,
            isSynthetic: false,
            notes: "Audited registered sale deed."
        );
        await repo.AddAsync(thirdDeed);

        var engine = new EstimationEngine(repo);

        var request = new CalculateEstimateRequest(
            Latitude: 11.0012,
            Longitude: 77.0874,
            LandUsage: LandUsageType.Residential,
            RadiusMeters: 1000.0,
            TargetArea: 4.0m,
            TargetAreaUnit: AreaUnit.Cent
        );

        var response = await engine.EstimateMarketPriceAsync(request);

        var success = Assert.IsType<EstimateSuccessResponse>(response);
        Assert.Equal("Success", success.Status);
        Assert.Equal(1, success.ComparableRecordCount);
        Assert.Equal(1050000m, Assert.Single(success.Observations!).RatePerCent);
        Assert.Null(success.GovernmentGuidelineReference);
        Assert.Null(success.AskingPriceReference);
        Assert.Null(success.TotalValuation);
    }

    [Fact]
    public async Task LocationWithNoComparableEvidence_ShouldReturn_InsufficientData()
    {
        var engine = new EstimationEngine(_repository);

        // Location with zero comparable records nearby (e.g. Ooty coordinates)
        var request = new CalculateEstimateRequest(
            Latitude: 11.4102,
            Longitude: 76.6950,
            LandUsage: LandUsageType.Residential,
            RadiusMeters: 1000.0
        );

        var response = await engine.EstimateMarketPriceAsync(request);

        var insufficient = Assert.IsType<EstimateInsufficientDataResponse>(response);
        Assert.Equal("NoLiveMarketData", insufficient.Status);
        Assert.Equal(0, insufficient.ComparableRecordsFound);
        Assert.Equal(1, insufficient.MinimumRequiredRecords);
        Assert.NotEmpty(insufficient.Recommendations);
    }
}
