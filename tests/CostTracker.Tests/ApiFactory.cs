using CostTracker.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CostTracker.Tests;

/// <summary>
/// Starts the real API in-process against a real SQL Server, using a throw-away database per test class.
/// Set CT_SQL to a connection string WITHOUT a Database (default targets the docker-compose SQL Server).
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"CostTrackerTest_{Guid.NewGuid():N}";

    public static string BaseConnection =>
        Environment.GetEnvironmentVariable("CT_SQL")
        ?? "Server=localhost,1433;User Id=sa;Password=Your_password123;TrustServerCertificate=True";

    public string ConnectionString => $"{BaseConnection};Database={_dbName}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            var existing = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<CostTrackerDb>));
            if (existing is not null) services.Remove(existing);
            services.AddDbContext<CostTrackerDb>(o => o.UseSqlServer(ConnectionString));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        try
        {
            SqlConnection.ClearAllPools();
            using var db = new CostTrackerDb(new DbContextOptionsBuilder<CostTrackerDb>().UseSqlServer(ConnectionString).Options);
            db.Database.EnsureDeleted();
        }
        catch { /* best-effort cleanup */ }
    }
}
