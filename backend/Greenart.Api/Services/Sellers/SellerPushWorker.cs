using System.Text.Json;
using System.Text.RegularExpressions;
using Greenart.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Services.Sellers;

public sealed class SellerPushWorker(IServiceScopeFactory scopes, IHttpClientFactory clients,
    ILogger<SellerPushWorker> log) : BackgroundService
{
    internal static bool ValidToken(string? token) => token is { Length: <= 256 } &&
        Regex.IsMatch(token, @"\AExpo(nent)?PushToken\[[A-Za-z0-9_-]{8,230}\]\z");

    internal sealed record Job(string Token, string Status, string? Feedback, string? Ticket);

    internal static object Message(Job job)
    {
        var (title, body) = job.Status switch
        {
            "Approved" => ("Seller verification approved", "You can now list your land in the Sell tab."),
            "Rejected" => ("Seller application rejected", "Reason: " + job.Feedback),
            "NeedsInformation" => ("Seller application needs corrections", job.Feedback ?? "Check the Sell tab."),
            _ => throw new ArgumentException("Invalid review status")
        };
        // Reserve room for provider metadata even for multibyte feedback.
        if (body.Length > 700) body = body[..(char.IsHighSurrogate(body[699]) ? 699 : 700)] + "… Open the app for details.";
        return new { to = job.Token, title, body, sound = "default", priority = "high",
            channelId = "seller-review", ttl = 86400, data = new { type = "seller-review" } };
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var cleanup = DateTime.MinValue;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
                if (DateTime.UtcNow >= cleanup)
                {
                    await db.Database.ExecuteSqlRawAsync("""
                        DELETE FROM seller_push p USING seller_applications a WHERE a.id=p.application_id
                        AND (p.expires_at <= now() OR p.attempts >= 8 OR a.version > p.version + 1)
                        """, ct);
                    cleanup = DateTime.UtcNow.AddHours(1);
                }
                var lease = Guid.NewGuid();
                var jobs = await Claim(db, lease, ct);
                using var client = clients.CreateClient("SellerPush");
                foreach (var job in jobs)
                {
                    try
                    {
                        var (done, ticket) = await Deliver(client, job, ct);
                        if (done)
                            await db.Database.ExecuteSqlInterpolatedAsync(
                                $"DELETE FROM seller_push WHERE token={job.Token} AND lease={lease}", ct);
                        else if (ticket != null)
                            await db.Database.ExecuteSqlInterpolatedAsync($"""
                                UPDATE seller_push SET ticket={ticket}, attempts=0, next_attempt=now()+interval '15 minutes'
                                WHERE token={job.Token} AND lease={lease}
                                """, ct);
                    }
                    catch (Exception) when (!ct.IsCancellationRequested)
                    {
                        log.LogWarning("Seller push request failed. Retrying after the lease expires.");
                    }
                }
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Seller push queue unavailable. Check database configuration and migration 008.");
            }
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
        }
    }

    // Use the committed review as the source of truth. Skip superseded decisions and
    // atomically lease each delivery so multiple API replicas can run this worker.
    internal static Task<List<Job>> Claim(GreenartDbContext db, Guid lease, CancellationToken ct) =>
        db.Database.SqlQuery<Job>($"""
            WITH due AS (
                SELECT p.token, a.status, a.applicant_feedback FROM seller_push p
                JOIN seller_applications a ON a.id=p.application_id AND a.user_id=p.user_id
                WHERE p.next_attempt <= now() AND p.expires_at > now() AND p.attempts < 8
                  AND a.version=p.version+1 AND a.status IN ('Approved','Rejected','NeedsInformation')
                ORDER BY p.next_attempt LIMIT 5 FOR UPDATE OF p SKIP LOCKED
            )
            UPDATE seller_push p SET lease={lease}, attempts=p.attempts+1,
                next_attempt=now()+interval '1 minute' * (1 << least(p.attempts, 5))
            FROM due WHERE due.token=p.token
            RETURNING p.token AS "Token", due.status AS "Status", due.applicant_feedback AS "Feedback", p.ticket AS "Ticket"
            """).ToListAsync(ct);

    internal async Task<(bool Done, string? Ticket)> Deliver(HttpClient client, Job job, CancellationToken ct)
    {
        using var response = job.Ticket is null
            ? await client.PostAsJsonAsync("send", Message(job), ct)
            : await client.PostAsJsonAsync("getReceipts", new { ids = new[] { job.Ticket } }, ct);
        response.EnsureSuccessStatusCode();
        var data = (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("data");
        if (job.Ticket != null && !data.TryGetProperty(job.Ticket, out data)) return (false, null);
        if (data.ValueKind == JsonValueKind.Array) data = data[0];
        if (data.GetProperty("status").GetString() == "ok")
            return job.Ticket != null ? (true, null) : (false, data.GetProperty("id").GetString());

        var invalid = data.TryGetProperty("details", out var details) &&
            details.TryGetProperty("error", out var error) && error.GetString() == "DeviceNotRegistered";
        if (!invalid) log.LogWarning("Expo rejected a seller notification. Verify push credentials.");
        return (invalid, null);
    }
}
