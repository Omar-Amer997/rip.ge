using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace rip.ge.Messaging;

public sealed class RabbitMqPublisher(
    IOptions<MessagingOptions> options,
    ILogger<RabbitMqPublisher> logger) : IMessagePublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task PublishAsync<T>(string messageType, T payload, CancellationToken cancellationToken = default)
    {
        var envelope = new MessageEnvelope<T>(messageType, Guid.NewGuid(), DateTimeOffset.UtcNow, payload);
        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(envelope, JsonOptions));
        await Task.Run(() => Publish(messageType, body), cancellationToken);
        logger.LogInformation("Published {MessageType} message", messageType);
    }

    private void Publish(string messageType, byte[] body)
    {
        var factory = CreateFactory(options.Value);
        using var connection = factory.CreateConnection();
        using var channel = connection.CreateModel();
        RabbitMqTopology.Declare(channel);
        var properties = channel.CreateBasicProperties();
        properties.Persistent = true;
        properties.ContentType = "application/json";
        properties.Type = messageType;
        properties.Headers = new Dictionary<string, object> { ["x-retry-count"] = 0 };
        channel.BasicPublish(RabbitMqTopology.EventsExchange, RoutingKeyFor(messageType), properties, body);
    }

    public static ConnectionFactory CreateFactory(MessagingOptions settings)
    {
        return new ConnectionFactory
        {
            HostName = settings.HostName,
            Port = settings.Port,
            UserName = settings.UserName,
            Password = settings.Password,
            VirtualHost = settings.VirtualHost,
            DispatchConsumersAsync = true,
        };
    }

    public static string RoutingKeyFor(string messageType) => messageType switch
    {
        "user.signed-up" => RabbitMqTopology.UserSignedUpRoutingKey,
        _ => throw new ArgumentOutOfRangeException(nameof(messageType), messageType, "Unknown message type."),
    };
}
