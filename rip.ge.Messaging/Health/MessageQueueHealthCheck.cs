using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using rip.ge.Messaging.Configuration;
using rip.ge.Messaging.Connection;

namespace rip.ge.Messaging.Health;

public class MessageQueueHealthCheck(
    MessageQueueConnection connection,
    IOptions<MessageQueueConfigurations> options) : IHealthCheck
{
    private readonly MessageQueueConfigurations _config = options.Value;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var channel = await connection.CreateChannelAsync(cancellationToken);
            return HealthCheckResult.Healthy($"Connected to RabbitMQ at {_config.Host}:{_config.Port}");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy(
                $"Cannot connect to RabbitMQ at {_config.Host}:{_config.Port}", ex);
        }
    }
}
