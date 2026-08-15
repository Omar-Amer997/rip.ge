using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using rip.ge.Messaging.Configuration;
using rip.ge.Messaging.Connection;
using rip.ge.Messaging.Serialization;
using rip.ge.Messaging.Topology;

namespace rip.ge.Messaging.Publishing;

public class RabbitMqMessagePublisher(
    ILogger<RabbitMqMessagePublisher> logger,
    MessageQueueConnection connection,
    IOptions<MessageQueueConfigurations> options) : IMessageBusPublisher
{
    private readonly MessageQueueConfigurations _config = options.Value;

    public async Task PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : notnull
    {
        var envelope = MessageSerializer.Wrap(message, MessageTypes.UserRegistered);

        logger.LogInformation("Publishing {MessageType} message {MessageId}", envelope.MessageType, envelope.MessageId);

        await using var channel = await connection.CreateChannelAsync(cancellationToken);
        await MessageQueueTopology.DeclareAsync(channel, _config, cancellationToken);

        var properties = new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = envelope.MessageId.ToString(),
            Type = envelope.MessageType,
            Timestamp = new AmqpTimestamp(envelope.OccurredOn.ToUnixTimeSeconds()),
        };

        var body = MessageSerializer.Serialize(envelope);
        await channel.BasicPublishAsync(
            _config.ExchangeName,
            _config.RoutingKey,
            mandatory: false,
            properties,
            body,
            cancellationToken);

        logger.LogInformation("Published {MessageType} message {MessageId}", envelope.MessageType, envelope.MessageId);
    }
}
