using System.Threading.Channels;

namespace Greenart.Api.Services.Auth;

public sealed class RecoveryEmailQueue(IServiceScopeFactory scopes, ILogger<RecoveryEmailQueue> logger) : BackgroundService
{
    private sealed record Delivery(string Email, string Name, string Code, DateTime ExpiresAt);
    private readonly Channel<Delivery> queue = Channel.CreateBounded<Delivery>(64);

    internal bool Enqueue(string email, string name, string code, DateTime expiresAt) =>
        queue.Writer.TryWrite(new(email, name, code, expiresAt));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var delivery in queue.Reader.ReadAllAsync(stoppingToken))
        {
            if (delivery.ExpiresAt <= DateTime.UtcNow) continue;
            using var scope = scopes.CreateScope();
            try
            {
                if (!await scope.ServiceProvider.GetRequiredService<IEmailSender>()
                    .SendOtpEmailAsync(delivery.Email, delivery.Name, delivery.Code, stoppingToken))
                    logger.LogWarning("Password recovery delivery did not complete.");
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Password recovery delivery deferred ({ErrorType}).", exception.GetType().Name);
            }
        }
    }
}
