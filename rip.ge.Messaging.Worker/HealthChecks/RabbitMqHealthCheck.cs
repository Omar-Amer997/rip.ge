using Microsoft.Extensions.Diagnostics.HealthChecks;
using rip.ge.Infrastructure.Messaging.Services;
using rip.ge.Messaging.Worker.Consumers;

namespace rip.ge.Messaging.Worker.HealthChecks;

/// <summary>
/// Worker health check that reports RabbitMQ connectivity (via the shared
/// <see cref="RabbitMqChannelProvider"/>) and whether the consumer is running.
/// </summary>
public sealed class RabbitMqHealthCheck(
    RabbitMqChannelProvider channelProvider,
    UserRegisteredMessageConsumer consumer,
    ILogger<RabbitMqHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var channel = await channelProvider.GetChannelAsync(cancellationToken);
            var isOpen = channel.IsOpen;
            var isConsuming = consumer.IsConsuming;

            return isOpen && isConsuming
                ? HealthCheckResult.Healthy("RabbitMQ connected and consumer running.")
                : HealthCheckResult.Unhealthy(
                    $"RabbitMQ open={isOpen}, consumer running={isConsuming}.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "RabbitMQ health check failed");
            return HealthCheckResult.Unhealthy($"RabbitMQ is unreachable: {ex.Message}");
        }
    }
}
