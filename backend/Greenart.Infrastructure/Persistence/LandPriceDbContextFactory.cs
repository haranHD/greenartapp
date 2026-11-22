using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Greenart.Infrastructure.Persistence;

public class LandPriceDbContextFactory : IDesignTimeDbContextFactory<LandPriceDbContext>
{
    public LandPriceDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<LandPriceDbContext>();

        // Default local dev connection string for design-time migrations
        var rawConnection = Environment.GetEnvironmentVariable("DATABASE_URL")
            ?? Environment.GetEnvironmentVariable("DB_CONNECTION_STRING")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Port=5432;Database=greenart_db;Username=postgres";

        var connectionString = rawConnection.Trim().Trim('"', '\'');
        if (connectionString.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
            connectionString.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var uri = new Uri(connectionString);
                var userInfo = uri.UserInfo.Split(':');
                var username = userInfo.Length > 0 ? Uri.UnescapeDataString(userInfo[0]) : "";
                var userPwd = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "";
                var host = uri.Host;
                var port = uri.Port > 0 ? uri.Port : 5432;
                var database = uri.AbsolutePath.TrimStart('/');

                var b = new Npgsql.NpgsqlConnectionStringBuilder
                {
                    Host = host,
                    Port = port,
                    Database = database,
                    Username = username,
                    Password = userPwd,
                    SslMode = Npgsql.SslMode.Prefer,
                    TrustServerCertificate = true
                };
                connectionString = b.ConnectionString;
            }
            catch { }
        }

        var password = Environment.GetEnvironmentVariable("DB_PASSWORD");
        if (!string.IsNullOrWhiteSpace(password) && !connectionString.Contains("Password=", StringComparison.OrdinalIgnoreCase))
        {
            connectionString = $"{connectionString.TrimEnd(';')};Password={password}";
        }

        optionsBuilder.UseNpgsql(connectionString, o => o.UseNetTopologySuite());

        return new LandPriceDbContext(optionsBuilder.Options);
    }
}

