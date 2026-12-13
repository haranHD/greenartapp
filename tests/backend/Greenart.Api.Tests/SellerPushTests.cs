using System.Net;
using System.Text.Json;
using Greenart.Api.Data;
using Greenart.Api.Services.Sellers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Greenart.Api.Tests;

public class SellerPushTests
{
    const string Token = "ExponentPushToken[example_device]";
    [Fact]
    public void PushIncludesDecisionAndOnlyPublicRejectionReason()
    {
        Assert.True(SellerPushWorker.ValidToken(Token));
        Assert.False(SellerPushWorker.ValidToken("some other address"));
        var rejected = JsonSerializer.SerializeToElement(SellerPushWorker.Message(new(Token,"Rejected","Missing deed",null)));
        Assert.Equal("Reason: Missing deed", rejected.GetProperty("body").GetString());
        var approved = JsonSerializer.SerializeToElement(SellerPushWorker.Message(new(Token,"Approved",null,null)));
        Assert.Contains("approved", approved.GetProperty("title").GetString());
        Assert.Equal("seller-review", approved.GetProperty("channelId").GetString());
    }

    sealed class FakeExpo : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.RequestUri!.AbsolutePath == "/send" ?
                """{"data":{"status":"ok","id":"abc"}}""" :
                """{"data":{"abc":{"status":"ok"}}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    [Fact]
    public async Task AcceptsTicketThenChecksReceipt()
    {
        using var client = new HttpClient(new FakeExpo()) { BaseAddress = new Uri("https://example.invalid/") };
        var worker = new SellerPushWorker(null!, null!, NullLogger<SellerPushWorker>.Instance);
        var job = new SellerPushWorker.Job(Token, "Approved", null, null);
        var ticket = await worker.Deliver(client, job, default);
        Assert.False(ticket.Done);
        Assert.Equal("abc", ticket.Ticket);
        Assert.True((await worker.Deliver(client, job with { Ticket = ticket.Ticket }, default)).Done);
    }

    [Fact]
    public async Task ClaimOnlyCommittedDecisionOnce()
    {
        var host = Environment.GetEnvironmentVariable("SELLER_PUSH_TEST_SOCKET");
        if (host == null) return;
        await using var db = new GreenartDbContext(new DbContextOptionsBuilder<GreenartDbContext>()
            .UseNpgsql($"Host={host};Database=postgres;Pooling=false", options => options.UseNetTopologySuite()).Options);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TEMP TABLE seller_applications(id uuid, user_id uuid, status text, version int, applicant_feedback text);
            CREATE TEMP TABLE seller_push (LIKE public.seller_push INCLUDING ALL);
            INSERT INTO seller_applications VALUES(gen_random_uuid(),gen_random_uuid(),'PendingReview',1,'Missing deed');
            INSERT INTO seller_push(token,user_id,application_id,version) SELECT 'test',user_id,id,version FROM seller_applications;
            """);
        Assert.Empty(await SellerPushWorker.Claim(db, Guid.NewGuid(), default));
        await db.Database.ExecuteSqlRawAsync("UPDATE seller_applications SET status='Rejected',version=2");
        var job = Assert.Single(await SellerPushWorker.Claim(db, Guid.NewGuid(), default));
        Assert.Equal("Missing deed", job.Feedback);
        Assert.Empty(await SellerPushWorker.Claim(db, Guid.NewGuid(), default));
    }
}
