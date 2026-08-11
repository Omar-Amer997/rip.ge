using System.Text.Json;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using rip.ge.Domain.Messaging.Interfaces;
using rip.ge.Messaging.Contracts.Messages;
using rip.ge.Messaging.Contracts.Topology;

namespace rip.ge.Infrastructure.Messaging.Services;

/// <summary>
/// RabbitMQ-backed <see cref="IUserRegisteredMessagePublisher"/>.
/// Publish failures are logged and swallowed so broker outages never fail
/// the surrounding operation (e.g. user signup). A production deployment
/// should wrap publishing in an outbox pattern (see docs/messaging/README.md).
/// </summary>
public sealed class RabbitMqUserRegisteredMessagePublisher(
    RabbitMqChannelProvider channelProvider,
    ILogger<RabbitMqUserRegisteredMessagePublisher> logger) : IUserRegisteredMessagePublisher
{
    public async Task PublishAsync(UserRegisteredMessage message, CancellationToken ct = default)
    {
        try
        {
            var channel = await channelProvider.GetChannelAsync(ct);

            var body = JsonSerializer.SerializeToUtf8Bytes(message);
            var properties = new BasicProperties
            {
                MessageId = message.MessageId.ToString(),
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
            };

            await channel.BasicPublishAsync(
                exchange: MessagingTopology.ExchangeName,
                routingKey: MessagingTopology.RoutingKey,
                mandatory: false,
                basicProperties: properties,
                body: body,
                cancellationToken: ct);

            logger.LogInformation(
                "Published {MessageType} message {MessageId} for user {UserId}",
                nameof(UserRegisteredMessage), message.MessageId, message.UserId);
        }
        catch (Exception ex)
        {
            // Preserve existing API behavior: a broker outage must not fail signup.
            logger.LogError(ex,
                "Failed to publish {MessageType} for user {UserId}",
                nameof(UserRegisteredMessage), message.UserId);
        }
    }
}
