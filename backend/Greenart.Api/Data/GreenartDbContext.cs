using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Data;

/// <summary>
/// Preserved PostgreSQL + PostGIS DbContext.
/// Never calls EnsureCreated or destructive migrations against the preserved database.
/// </summary>
public sealed class GreenartDbContext(DbContextOptions<GreenartDbContext> options) : DbContext(options)
{
}

public sealed class DatabaseHealthService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly bool _isConfigured;

    public DatabaseHealthService(IServiceProvider serviceProvider, bool isConfigured)
    {
        _serviceProvider = serviceProvider;
        _isConfigured = isConfigured;
    }

    public async Task<DatabaseStatusSnapshot> CheckStatusAsync(CancellationToken cancellationToken)
    {
        if (!_isConfigured)
        {
            return new DatabaseStatusSnapshot("NotConfigured", false, "No PostgreSQL connection string configured.");
        }

        try
        {
            using var scope = _serviceProvider.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
            var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? new DatabaseStatusSnapshot("Connected", true, null)
                : new DatabaseStatusSnapshot("Unavailable", false, "PostgreSQL connection check returned false.");
        }
        catch (Exception ex)
        {
            return new DatabaseStatusSnapshot("Unavailable", false, ex.GetType().Name);
        }
    }
}

public sealed record DatabaseStatusSnapshot(string Status, bool Connected, string? Detail);
