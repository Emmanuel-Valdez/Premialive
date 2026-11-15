using LiveContest.Infrastructure.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace LiveContest.Api.HealthChecks;

public class DbHealthCheck : IHealthCheck
{
    private readonly ApplicationDbContext _db;

    public DbHealthCheck(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        return await _db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy("PostgreSQL disponible")
            : HealthCheckResult.Unhealthy("PostgreSQL no disponible");
    }
}
