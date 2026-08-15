using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using rip.ge.MessageWorker.Data;

namespace rip.ge.MessageWorker.Health;

public class ProcessedMessageDbContextHealthCheck(ProcessedMessageDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        return await db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy("Worker database is reachable")
            : HealthCheckResult.Unhealthy("Cannot connect to the worker database");
    }
}
