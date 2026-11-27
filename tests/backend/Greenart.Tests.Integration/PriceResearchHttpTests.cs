using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Greenart.Application.Common.Interfaces;
using Greenart.Application.DTOs;
using Greenart.Domain.Entities;
using Greenart.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Greenart.Tests.Integration;
public class PriceResearchHttpTests
{
    private const string AdminKey = "test-only-price-admin";
    private static WebApplicationFactory<Program> Factory() {
        var dbName = Guid.NewGuid().ToString();
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder => {
            builder.UseEnvironment("Testing"); builder.UseSetting("Database:InitializeOnStartup", "false");
            builder.UseSetting("JWT_SECRET_KEY", "PriceResearchTestOnlySigningKeyWithMoreThan32Characters!");
            builder.UseSetting("ADMIN_API_KEY", AdminKey);
            builder.ConfigureServices(services => {
                services.RemoveAll<DbContextOptions<LandPriceDbContext>>();
                services.RemoveAll<LandPriceDbContext>();
                services.AddScoped(_ => new LandPriceDbContext(new DbContextOptionsBuilder<LandPriceDbContext>().UseInMemoryDatabase(dbName).Options));
                services.RemoveAll<IPriceResearchModels>();
                services.RemoveAll<ILandMarketResearchService>();
                services.AddSingleton<FakeModels>(); services.AddSingleton<IPriceResearchModels>(sp => sp.GetRequiredService<FakeModels>());
                services.AddSingleton<ILandMarketResearchService>(sp => sp.GetRequiredService<FakeModels>());
            });
        });
    }
    private static async Task<JsonElement> Send(HttpClient client, string path, object body) {
        using var response = await client.PostAsJsonAsync("/api/v1/admin/price-research/" + path, body);
        var json = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {json}");
        return JsonDocument.Parse(json).RootElement.Clone();
    }
    private static Task<JsonElement> Create(HttpClient client) => Send(client, "", new {
        locality = "Bhavani", district = "Erode", latitude = 11.4471, longitude = 77.684,
        landUsage = 1, coverageRadiusMeters = 500, roadAccess = "Layout Road", context = "Near schools", area = 5, areaUnit = "Cent", taluk = "Bhavani" });
    private static string Version(JsonElement item) => item.GetProperty("version").GetString()!;
    private static string Id(JsonElement item) => item.GetProperty("id").GetString()!;
    private static async Task<JsonElement> Public(HttpClient client, string query = "") {
        var response = await client.GetAsync("/api/v1/pricing/broker-range?latitude=11.4471&longitude=77.684&landUsage=1&roadAccess=Layout%20Road" + query);
        response.EnsureSuccessStatusCode(); return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("range").Clone();
    }
    [Fact] public async Task ResearchRequiresAdminBeforeAnyProviderOrDatabaseAccess() {
        using var factory = Factory(); using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/admin/price-research/")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/admin/price-research/", new {})).StatusCode);
    }
    [Fact] public async Task BrokerReviewDecisionsAreAuditedAndPublicRangesStayUnavailable() {
        using var factory = Factory(); using var client = factory.CreateClient(); client.DefaultRequestHeaders.Add("X-Admin-Key", AdminKey);
        var draft = await Create(client); Assert.Equal(JsonValueKind.Null, (await Public(client)).ValueKind);
        var id = Id(draft);
        using var premature = await client.PostAsJsonAsync($"/api/v1/admin/price-research/{id}/decision", new {
            version = Version(draft), action = "Approve", lowPerCent = 400000, highPerCent = 500000,
            validUntilUtc = DateTime.UtcNow.AddDays(30), notes = "Checked" });
        Assert.Equal(HttpStatusCode.Conflict, premature.StatusCode);
        var researched = await Send(client, id + "/research", new { version = Version(draft) });
        Assert.Equal(1, researched.GetProperty("proposals").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, (await Public(client)).ValueKind);
        var reviewed = await Send(client, id + "/broker-review", new { version = Version(researched), brokerName = "Internal Broker Name",
            evidence = "Private broker evidence with three documented local references.", observationCount = 3,
            lowPerCent = 400000, highPerCent = 500000, observedAtUtc = DateTime.UtcNow.AddDays(-1) });
        Assert.Equal(JsonValueKind.Null, (await Public(client)).ValueKind);
        var approved = await Send(client, id + "/decision", new { version = Version(reviewed), action = "Approve",
            lowPerCent = 410000, highPerCent = 490000, validUntilUtc = DateTime.UtcNow.AddDays(30), notes = "Checked and adjusted after broker review" });
        Assert.Equal(JsonValueKind.Null, (await Public(client)).ValueKind);
        Assert.Equal(JsonValueKind.Null, (await Market(client)).ValueKind);
        await Send(client, id + "/decision", new { version = Version(approved), action = "Withdraw", lowPerCent = 0, highPerCent = 0,
            validUntilUtc = DateTime.UtcNow, notes = "Conditions have changed" });
        Assert.Equal(JsonValueKind.Null, (await Public(client)).ValueKind);
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<LandPriceDbContext>();
        Assert.Equal(0, await db.LandPriceRecords.CountAsync());
        Assert.Equal(6, await db.AuditEvents.CountAsync(x => x.EntityType == "PriceResearch"));
        Assert.Equal(400000, (await db.PriceResearch.SingleAsync()).BrokerLowPerCent);
    }
    [Fact] public async Task StaleVersionAndDuplicateResearch_AreRejectedWithoutRerunningModels() {
        using var factory = Factory(); using var client = factory.CreateClient(); client.DefaultRequestHeaders.Add("X-Admin-Key", AdminKey);
        var draft = await Create(client); var id = Id(draft);
        var researched = await Send(client, id + "/research", new { version = Version(draft) });
        foreach (var version in new[] { Version(draft), Version(researched) }) {
            using var response = await client.PostAsJsonAsync($"/api/v1/admin/price-research/{id}/research", new { version });
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }
        var models = (FakeModels)factory.Services.GetRequiredService<IPriceResearchModels>(); Assert.Equal(1, models.Calls);
    }
    private static async Task<JsonElement> Market(HttpClient client, string? query = null) {
        var response = await client.GetAsync("/api/v1/pricing/market-range?" + (query ?? "latitude=11.4471&longitude=77.684&landUsage=1&roadAccess=Layout%20Road&area=5&areaUnit=Cent"));
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("range").Clone();
    }
    private static async Task SignInCustomer(WebApplicationFactory<Program> factory, HttpClient client) {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LandPriceDbContext>();
        var account = new User(Guid.NewGuid(), "customer-" + Guid.NewGuid() + "@example.test", "Test Customer", "test-subject-" + Guid.NewGuid(), isEmailVerified: true);
        db.Users.Add(account); await db.SaveChangesAsync();
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(account);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
    }
    private static object MobileRequest(Guid? requestId = null, double latitude = 11.4471) => new {
        requestId = requestId ?? Guid.NewGuid(), locality = "Bhavani", district = "Erode", latitude, longitude = 77.684,
        landUsage = 1, roadAccess = "Layout Road", area = 5, areaUnit = "Cent", taluk = "Bhavani" };
    private static async Task<JsonElement> LiveValuation(HttpClient client, string locality, double latitude, double longitude = 77.684) {
        using var response = await client.PostAsJsonAsync("/api/v1/pricing/research", new {
            requestId = Guid.NewGuid(), liveValuation = true, locality, district = "Erode",
            latitude, longitude, landUsage = 1, roadAccess = ""
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    [Fact] public async Task MobilePricing_ReturnsUnavailableWithoutStartingResearch()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await SignInCustomer(factory, client);

        var result = await LiveValuation(client, "Bhavani", 11.4471);
        Assert.Equal("NoLiveMarketData", result.GetProperty("status").GetString());
        Assert.Equal("ValuationDisabled", result.GetProperty("unavailableReason").GetString());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("price").ValueKind);
        Assert.Equal(11.4471, result.GetProperty("targetCoordinates").GetProperty("latitude").GetDouble());

        using var response = await client.PostAsJsonAsync("/api/v1/pricing/research", MobileRequest());
        response.EnsureSuccessStatusCode();
        var legacy = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("NoEstimate", legacy.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, legacy.GetProperty("range").ValueKind);
        Assert.Equal(0, factory.Services.GetRequiredService<FakeModels>().Calls);
        using var scope = factory.Services.CreateScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<LandPriceDbContext>().PriceResearch.CountAsync());
    }

    [Fact] public async Task MobileGeneration_RequiresAuthentication_AndMakesNoAnonymousCalls() {
        using var factory = Factory(); using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/pricing/research", MobileRequest())).StatusCode);
        Assert.Equal(0, ((FakeModels)factory.Services.GetRequiredService<IPriceResearchModels>()).Calls);
    }
    [Fact] public async Task MobilePricing_RejectsInvalidPin()
    {
        using var factory = Factory();
        using var client = factory.CreateClient();
        await SignInCustomer(factory, client);

        using var response = await client.PostAsJsonAsync("/api/v1/pricing/research", MobileRequest(latitude: 0));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact] public async Task MobileGeneration_UnverifiedEmailAccountCannotSpendCredits() {
        using var factory = Factory(); using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<LandPriceDbContext>();
        var account = new User(Guid.NewGuid(), "unverified@example.test", "Unverified", "email:unverified@example.test");
        db.Users.Add(account); await db.SaveChangesAsync();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",
            scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(account));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/pricing/research", MobileRequest())).StatusCode);
        Assert.Equal(0, ((FakeModels)factory.Services.GetRequiredService<IPriceResearchModels>()).Calls);
    }
    [Fact] public async Task GroundedResearchDetailsProtectBrokerContactsAndRetainOriginalAiWithAuditableDecisions() {
        using var factory = Factory(); using var client = factory.CreateClient(); client.DefaultRequestHeaders.Add("X-Admin-Key", AdminKey);
        var draft = await Create(client); var id = Id(draft);
        var researched = await Send(client, id+"/research", new { version=Version(draft) });
        var originalAi = researched.GetProperty("research").GetRawText();
        var reviewed = await Send(client, id+"/broker-review", new { version=Version(researched), brokerName="Private Broker", brokerId="b1",
            contactReference="private-contact-123", brokerLocality="Bhavani", evidence="Independent local opinion from documented broker consultation.",
            observationCount=3, lowPerCent=400000, typicalPerCent=550000, highPerCent=650000, observedAtUtc=DateTime.UtcNow.AddDays(-1), evidenceType="BrokerMarketOpinion", landCategory=1 });
        var approved = await Send(client,id+"/decision",new {version=Version(reviewed),action="Approve",lowPerCent=400000,highPerCent=650000,validUntilUtc=DateTime.UtcNow.AddDays(20),notes="Reviewed as a broker opinion, not as a completed sale"});
        Assert.Equal(originalAi,approved.GetProperty("research").GetRawText());
        var details=JsonDocument.Parse(await client.GetStringAsync("/api/v1/admin/price-research/"+id)).RootElement;
        var broker=details.GetProperty("brokerObservations")[0];Assert.Equal("BrokerMarketOpinion",broker.GetProperty("sourceCategory").GetString());
        Assert.Equal(9.09m,broker.GetProperty("differencePercentage").GetDecimal());Assert.Equal("Approved",broker.GetProperty("verificationStatus").GetString());
        Assert.Contains("previousStatus",details.GetProperty("history").GetRawText());
        using var anonymous=factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,(await anonymous.GetAsync("/api/v1/admin/price-research/"+id)).StatusCode);
        using var evidenceResponse = await anonymous.GetAsync("/api/v1/pricing/research/"+id+"/evidence");
        Assert.Equal(HttpStatusCode.Gone, evidenceResponse.StatusCode);
        var evidence = await evidenceResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("private-contact-123",evidence);Assert.DoesNotContain("Private Broker",evidence);
        var filtered=JsonDocument.Parse(await client.GetStringAsync("/api/v1/admin/price-research/?district=Erode&taluk=Bhavani&brokerStatus=Reviewed")).RootElement;
        Assert.Equal(1,filtered.GetArrayLength());
        using var scope=factory.Services.CreateScope();var db=scope.ServiceProvider.GetRequiredService<LandPriceDbContext>();
        Assert.Equal(3,await db.MarketResearchEvidence.CountAsync());Assert.Equal(0,await db.LandPriceRecords.CountAsync());
    }
    [Fact] public async Task CorrectionAndInsufficientDecisionsAreVersionedAndNeverPublishPrices() {
        using var factory=Factory();using var client=factory.CreateClient();client.DefaultRequestHeaders.Add("X-Admin-Key",AdminKey);
        var draft=await Create(client);var id=Id(draft);
        var corrected=await Send(client,id+"/decision",new{version=Version(draft),action="RequestCorrection",lowPerCent=0,highPerCent=0,validUntilUtc=DateTime.UtcNow,notes="Obtain reliable source dates and precise location evidence"});
        Assert.Equal("NeedsCorrection",corrected.GetProperty("status").GetString());
        var insufficient=await Send(client,id+"/decision",new{version=Version(corrected),action="InsufficientEvidence",lowPerCent=0,highPerCent=0,validUntilUtc=DateTime.UtcNow,notes="No adequate independent supporting evidence"});
        Assert.Equal("InsufficientEvidence",insufficient.GetProperty("status").GetString());Assert.Equal(JsonValueKind.Null,(await Market(client)).ValueKind);
    }
    [Fact] public async Task AuthorizedSourcesRequireAdminAndExplicitRights_AndDoNotRunGemini() {
        using var factory=Factory();using var client=factory.CreateClient();client.DefaultRequestHeaders.Add("X-Admin-Key",AdminKey);
        var draft=await Create(client);var id=Id(draft);
        object Sources(bool permission) => new { version=Version(draft), sources=Enumerable.Range(1,3).Select(i=>new { name="Client listing "+i,url="https://listings.example.com/plot-"+i,
            rightsReference="private client contract allowing retrieval storage and display",retrievalAndStorageAuthorized=permission,publicDisplayAuthorized=true }).ToArray() };
        using var anonymous=factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,(await anonymous.PostAsJsonAsync("/api/v1/admin/price-research/"+id+"/sources",Sources(true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync("/api/v1/admin/price-research/"+id+"/sources",Sources(false))).StatusCode);
        var registered=await Send(client,id+"/sources",Sources(true));
        Assert.Equal(3,registered.GetProperty("authorizedSources").GetArrayLength());
        Assert.Equal(id,registered.GetProperty("authorizedSources")[0].GetProperty("registeredForResearchId").GetString());
        Assert.Equal(0,((FakeModels)factory.Services.GetRequiredService<IPriceResearchModels>()).Calls);
        using var evidenceResponse = await anonymous.GetAsync("/api/v1/pricing/research/"+id+"/evidence");
        Assert.Equal(HttpStatusCode.Gone, evidenceResponse.StatusCode);
        var evidence = await evidenceResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("private client contract",evidence);
    }
    [Fact] public async Task NewSourceReferencesPreserveAlreadyAnalysedOriginalResults() {
        using var factory=Factory();using var client=factory.CreateClient();client.DefaultRequestHeaders.Add("X-Admin-Key",AdminKey);
        var draft=await Create(client);var id=Id(draft);var researched=await Send(client,id+"/research",new{version=Version(draft)});
        var original=researched.GetProperty("research").GetRawText();
        var followup=await Send(client,id+"/sources",new{version=Version(researched),sources=Enumerable.Range(1,3).Select(i=>new { name="Client source "+i,url="https://listings.example.com/plot-"+i,
            rightsReference="Client permission reference for retrieval storage analysis and public display",retrievalAndStorageAuthorized=true,publicDisplayAuthorized=true }).ToArray()});
        Assert.NotEqual(id,Id(followup));Assert.Equal(id,followup.GetProperty("supersedesResearchId").GetString());
        var details=JsonDocument.Parse(await client.GetStringAsync("/api/v1/admin/price-research/"+id)).RootElement;
        Assert.Equal(original,details.GetProperty("item").GetProperty("research").GetRawText());
        Assert.Equal(1,((FakeModels)factory.Services.GetRequiredService<IPriceResearchModels>()).Calls);
    }
    private class FakeModels : IPriceResearchModels, ILandMarketResearchService {
        public bool IsConfigured => Enabled;
        public int Calls;
        public bool Enabled = true;
        public IReadOnlyList<ResearchProviderStatus> GetStatus() => [new("OpenAI", Enabled), new("Claude", Enabled), new("Gemini", Enabled)];
        public async Task<GroundedResearchOutcome> AnalyzeAsync(LandResearchInput input, CancellationToken ct) {
            await ResearchAsync(new PriceResearch(input.Locality, input.District, input.Latitude, input.Longitude, input.LandUsage, input.RadiusMeters, input.RoadAccess, input.Context), ct);
            var outer = input.Locality == "Bhavani outskirts";
            var count = outer ? 1 : 3;
            var initial = outer ? 200000m : 300000m;
            var a = new GroundedMarketAssessment { ResearchId = input.ResearchId, ModelName = "test-grounded-gemini", GroundingStatus = "AuthorizedSourcesRetrieved",
                Status = "PassedEvidenceReview", SourceCount = count,
                LowPerCent = 400000m, HighPerCent = 600000m, TypicalPerCent = 500000m,
                TypicalPerSqFt = Math.Round(500000m/435.6m,2), AttemptedCalls = 1 };
            a.Evidence = Enumerable.Range(1,count).Select(i => new MarketEvidenceAssessment { Id = "e"+i,
                Observation = new MarketEvidenceCandidate { SourceCategory="AdvertisedAskingPrice", Currency="INR", SourceName="Public listing "+i, SourceUrl="https://example.com/listing-"+i,
                    LandCategory=(int)input.LandUsage, Latitude=input.Latitude + i * 0.0001, Longitude=input.Longitude,
                    Area=5, AreaUnit="Cent", AskingPrice=(initial + i * 100000) * 5, ObservationDate=DateTime.UtcNow.AddDays(-1), LocationDescription="Bhavani, Erode" },
                ResolvedUrl="https://example.com/listing-"+i, Status="EligibleAskingObservation", RetrievalStatus="Retrieved", RetrievedAtUtc=DateTime.UtcNow,
                AreaSqFt=2178, RatePerCent=initial + i * 100000, RatePerSqFt=Math.Round((initial + i * 100000m)/435.6m,2) }).ToList();
            return new(a, new MarketEvidenceReview { ResearchId=input.ResearchId, Status="PassedEvidenceReview", ReviewerModel="test-review",
                AcceptedEvidenceIds=Enumerable.Range(1,count).Select(i => "e"+i).ToArray(), AttemptedCalls=1 });
        }
        public Task<IReadOnlyList<ModelPriceProposal>> ResearchAsync(PriceResearch research, CancellationToken ct) {
            Interlocked.Increment(ref Calls);
            return Task.FromResult<IReadOnlyList<ModelPriceProposal>>(new[] { "OpenAI", "Claude", "Gemini" }.Select((p, i) =>
                new ModelPriceProposal(p, "test", "Proposed", 400000 + i * 50000, 500000 + i * 50000, "Unvalidated hypothesis", [], DateTime.UtcNow)).ToArray());
        }
    }
}
