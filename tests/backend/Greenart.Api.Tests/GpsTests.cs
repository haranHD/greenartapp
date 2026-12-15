using System.Security.Claims;
using System.Text.Json;
using Greenart.Api.Contracts.Requests;
using Greenart.Api.Controllers;
using Greenart.Api.Models;
using Greenart.Api.Services.Location;
using Greenart.Api.Services.Properties;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using SkiaSharp;
using Xunit;

namespace Greenart.Api.Tests;

public sealed partial class PropertyServiceTests
{
    private sealed class OfflineLocation : ILocationService
    {
        public Task<ResolvedLocation> ResolveAsync(double latitude, double longitude, LocationHintDto? hint, CancellationToken cancellationToken)
            => Task.FromResult(new ResolvedLocation());
    }
    private sealed class CustomerAccess : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName)
            => Task.FromResult(policyName == "CustomerPolicy" ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements)
            => throw new NotSupportedException();
    }

    [Fact]
    public async Task EvidenceIsPrivateIdempotentAndSeparateFromPublication()
    {
        var (service, db) = CreateHarness();
        var seller = await SeedSellerAsync(db, SellerStatus.Approved);
        var admin = await SeedAdminAsync(db);
        var listing = (await service.CreateDraftAsync(seller.Id, new PropertyUpsertRequest {
            Title = "Test residential plot", Locality = "Perundurai", District = "Erode",
            LandUsage = LandUsage.Residential, Area = 10, AreaUnit = PropertyAreaUnit.Cents,
            AskingPriceTotal = 2500000, Latitude = 11.275612, Longitude = 77.587234
        },default)).Data!.Id;
        var api = new GpsController(db,service,new OfflineLocation(),new ConfigurationBuilder().Build(),new CustomerAccess());
        void Login(Guid id) => api.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier,id.ToString()) },"test")) } };
        var now = DateTimeOffset.UtcNow;
        var fix = new GpsFix(Guid.NewGuid(),11.277612,77.587234,9,now,now.AddSeconds(-1),330,true);
        using var bitmap = new SKBitmap(900,1200);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.LightSkyBlue);
        using var paint = new SKPaint { Color = SKColors.OliveDrab };
        canvas.DrawRect(0,500,900,700,paint);
        paint.Color = SKColors.DarkGreen;
        canvas.DrawCircle(210,525,126,paint);
        paint.Color = SKColors.Wheat;
        canvas.DrawRect(500,425,290,185,paint);
        var bytes = GpsImage.Encode(bitmap);
        Task<IActionResult> Send(byte[] data) => api.Upload(listing,new FormFile(new MemoryStream(data),0,data.Length,"file","test.jpg") {
            Headers = new HeaderDictionary(), ContentType = "image/jpeg" },JsonSerializer.Serialize(fix),default);
        Login(Guid.NewGuid());
        Assert.IsType<ForbidResult>(await Send(bytes));
        Login(seller.Id);
        Assert.IsType<BadRequestObjectResult>(await api.Preview(listing,fix with { Latitude = 98 },default));
        Assert.IsType<BadRequestObjectResult>(await Send([1,2,3]));
        Assert.IsType<OkObjectResult>(await Send(bytes));
        Assert.IsType<OkObjectResult>(await Send(bytes));
        var evidence = Assert.Single(db.Evidence);
        Assert.Single(db.ListingMedia);
        Assert.InRange(evidence.Distance,222,223);
        Assert.True(evidence.Mismatch);
        Assert.True(evidence.Mocked);
        Assert.Equal(bytes,evidence.Original);
        Assert.NotEqual(bytes,evidence.Watermarked);
        Assert.IsType<FileContentResult>(await api.Photo(listing,fix.Id,"watermarked",default));
        Login(Guid.NewGuid());
        Assert.IsType<NotFoundResult>(await api.Photo(listing,fix.Id,"original",default));
        Login(admin.Id);
        foreach (var method in new[] { "Review","List" })
            Assert.Contains(typeof(GpsController).GetMethod(method)!.GetCustomAttributes(false),a => a is AuthorizeAttribute { Policy: "AdministratorPolicy" });
        foreach (var action in new[] { "Flagged","Replacement","Rejected","Accepted" })
            Assert.IsType<OkObjectResult>(await api.Review(listing,fix.Id,new(action,"test"),default));
        Assert.Equal(4,db.EvidenceReviews.Count());
        Assert.Equal(ListingStatus.Draft,db.MarketplaceListings.Single().Status);
        var details = JsonSerializer.Serialize(((OkObjectResult)await api.List(listing,default)).Value);
        Assert.Contains("Accepted",details);
        Assert.DoesNotContain("Original",details);
        if (Environment.GetEnvironmentVariable("GPS_FIXTURE_DIR") is string dir)
        {
            File.WriteAllBytes(Path.Combine(dir,"original.jpg"),bytes);
            File.WriteAllBytes(Path.Combine(dir,"watermarked.jpg"),evidence.Watermarked);
            File.WriteAllText(Path.Combine(dir,"lines.json"),JsonSerializer.Serialize(GpsImage.Lines(evidence)));
        }
    }
}
