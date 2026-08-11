using Microsoft.Extensions.Diagnostics.HealthChecks;
using rip.ge.Infrastructure.Messaging.Services;

namespace rip.ge.Api.Messaging.HealthChecks;

/// <summary>
/// Api health check that verifies RabbitMQ connectivity via the shared
/// <see cref="RabbitMqChannelProvider"/>. A broker outage reports Unhealthy
/// but never affects the signup flow (publishing is best-effort).
/// </summary>
public sealed class RabbitMqHealthCheck(
    RabbitMqChannelProvider channelProvider,
    ILogger<RabbitMqHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var channel = await channelProvider.GetChannelAsync(cancellationToken);
            return channel.IsOpen
                ? HealthCheckResult.Healthy("RabbitMQ connection is open.")
                : HealthCheckResult.Unhealthy("RabbitMQ connection is not open.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "RabbitMQ health check failed");
            return HealthCheckResult.Unhealthy($"RabbitMQ is unreachable: {ex.Message}");
        }
    }
}
