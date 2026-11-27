using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Application.Services;
using Greenart.Domain.Entities;
using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;
using Greenart.Infrastructure.Repositories;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Greenart.Tests.Integration;

public class AiIntelligenceEndpointHttpTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public AiIntelligenceEndpointHttpTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PostAiIntelligence_WhenEvidenceIsInsufficient_ReturnsUnavailableWithNullRates()
    {
        var clientFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(ILandPriceRepository));
                if (descriptor != null) services.Remove(descriptor);
                services.AddScoped<ILandPriceRepository, CoimbatorePilotRepository>();
            });
        });

        var client = clientFactory.CreateClient();

        // Location far from pilot data with 0 completed sale records
        var request = new AiLandPriceIntelligenceRequest(
            Latitude: 13.0827,
            Longitude: 80.2707,
            LandUsage: LandUsageType.Residential,
            TargetArea: 5.0m,
            TargetAreaUnit: AreaUnit.Cent,
            Locality: "Remote Outskirts",
            District: "Chennai"
        );

        var response = await client.PostAsJsonAsync("/api/v1/estimates/ai-intelligence", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<AiLandPriceIntelligenceResponse>(json, JsonOptions);

        Assert.NotNull(result);
        Assert.Equal("NoLiveMarketData", result.Status);
        // Core Principle: NO price may be invented when evidence is insufficient
        Assert.Null(result.EstimatedCurrentPricePerCent);
        Assert.Null(result.EstimatedCurrentPricePerSqFt);
        Assert.Null(result.TotalValuation);
        Assert.Null(result.FactorBreakdown);
        Assert.Equal("Market valuation", result.SectionLabel);
        Assert.Contains("temporarily unavailable", result.PriceRangeSummary);
    }

    [Fact]
    public async Task PricingEndpoints_IgnoreVerifiedRecordsFromHistoricalCsvImport()
    {
        var testRecords = new List<LandPriceRecord>();
        var repository = new TestInMemoryLandPriceRepository(testRecords);
        var importer = new CsvLandPriceImporter(repository, NullLogger<CsvLandPriceImporter>.Instance);
        var recentDate = DateTime.UtcNow.AddDays(-7).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var csv =
            "locality,taluk,surveyNumber,latitude,longitude,landUsage,area,unit,price,sourceCategory,sourceReference,observationDate,district\n" +
            $"Kannampalayam,Sulur,SF 100/1,11.0010,77.0870,Residential,1,Cent,950000,VerifiedTransaction,SRO deed 100/1,{recentDate},Coimbatore\n" +
            $"Kannampalayam,Sulur,SF 100/2,11.0012,77.0872,Residential,1,Cent,1050000,VerifiedTransaction,SRO deed 100/2,{recentDate},Coimbatore\n" +
            $"Kannampalayam,Sulur,SF 100/3,11.0014,77.0874,Residential,1,Cent,1150000,VerifiedTransaction,SRO deed 100/3,{recentDate},Coimbatore\n";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var batch = await importer.ProcessCsvAsync(stream, dryRun: false);
        Assert.Equal(3, batch.ImportedRows);
        Assert.All(testRecords, record =>
        {
            record.MarkVerified();
            Assert.True(record.IsEligibleForMarketEstimation(DateTime.UtcNow));
        });

        var clientFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(ILandPriceRepository));
                if (descriptor != null) services.Remove(descriptor);
                services.AddScoped<ILandPriceRepository>(_ => new TestInMemoryLandPriceRepository(testRecords));
            });
        });

        var client = clientFactory.CreateClient();

        var request = new AiLandPriceIntelligenceRequest(
            Latitude: 11.0012,
            Longitude: 77.0874,
            LandUsage: LandUsageType.Residential,
            TargetArea: 3.0m,
            TargetAreaUnit: AreaUnit.Cent,
            Locality: "Kannampalayam",
            District: "Coimbatore"
        );

        var response = await client.PostAsJsonAsync("/api/v1/estimates/ai-intelligence", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<AiLandPriceIntelligenceResponse>(json, JsonOptions);

        Assert.NotNull(result);
        Assert.Equal("NoLiveMarketData", result.Status);
        Assert.Null(result.EstimatedCurrentPricePerCent);
        Assert.Null(result.EstimatedCurrentPricePerSqFt);
        Assert.Null(result.TotalValuation);
        Assert.Null(result.Observations);

        using var estimateResponse = await client.PostAsJsonAsync("/api/v1/estimates/calculate",
            new CalculateEstimateRequest(request.Latitude, request.Longitude, ForceFresh: true));
        estimateResponse.EnsureSuccessStatusCode();
        using var estimate = JsonDocument.Parse(await estimateResponse.Content.ReadAsStringAsync());
        Assert.Equal("NoLiveMarketData", estimate.RootElement.GetProperty("status").GetString());
        Assert.Equal(0, estimate.RootElement.GetProperty("comparableRecordsFound").GetInt32());
        Assert.False(estimate.RootElement.TryGetProperty("priceRangePerCent", out _));
    }

    private sealed class TestInMemoryLandPriceRepository : ILandPriceRepository
    {
        private readonly List<LandPriceRecord> _records;
        public TestInMemoryLandPriceRepository(List<LandPriceRecord> records) => _records = records;

        public Task<IReadOnlyList<LandPriceRecord>> GetAllAsync(string? locality = null, LandUsageType? landUsage = null, SourceCategory? sourceCategory = null, string? district = null, CancellationToken cancellationToken = default)
        {
            var res = _records.AsEnumerable();
            if (landUsage.HasValue) res = res.Where(r => r.LandUsage == landUsage.Value);
            return Task.FromResult<IReadOnlyList<LandPriceRecord>>(res.ToList());
        }

        public Task<IReadOnlyList<LandPriceRecord>> GetNearbyComparableAsync(double latitude, double longitude, double radiusMeters, LandUsageType landUsage, CancellationToken cancellationToken = default)
        {
            var target = new GeoCoordinate(latitude, longitude);
            var res = _records.Where(r => r.Coordinates.IsWithinRadius(target, radiusMeters) && r.LandUsage == landUsage).ToList();
            return Task.FromResult<IReadOnlyList<LandPriceRecord>>(res);
        }

        public Task<IReadOnlyList<(LandPriceRecord Record, double DistanceMeters)>> GetNearbyAsync(double latitude, double longitude, double radiusMeters, LandUsageType? landUsage = null, CancellationToken cancellationToken = default)
        {
            var target = new GeoCoordinate(latitude, longitude);
            var res = _records
                .Where(r => !landUsage.HasValue || r.LandUsage == landUsage.Value)
                .Select(r => (Record: r, DistanceMeters: Math.Round(r.Coordinates.DistanceToMeters(target), 1)))
                .Where(x => x.DistanceMeters <= radiusMeters)
                .OrderBy(x => x.DistanceMeters)
                .ToList();
            return Task.FromResult<IReadOnlyList<(LandPriceRecord Record, double DistanceMeters)>>(res);
        }

        public Task<LandPriceRecord?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_records.FirstOrDefault(r => r.Id == id));
        public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_records.Any(r => r.Id == id));
        public Task AddAsync(LandPriceRecord record, CancellationToken cancellationToken = default) { _records.Add(record); return Task.CompletedTask; }
        public Task AddRangeAsync(IEnumerable<LandPriceRecord> records, CancellationToken cancellationToken = default) { _records.AddRange(records); return Task.CompletedTask; }
        public Task UpdateAsync(LandPriceRecord record, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RecordImportBatchAsync(ImportBatch batch, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<ImportBatch>> GetImportBatchesAsync(int limit = 20, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ImportBatch>>(new List<ImportBatch>());
        public Task RecordAuditEventAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<AuditEvent>> GetAuditEventsAsync(int limit = 50, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AuditEvent>>(new List<AuditEvent>());
    }
}
