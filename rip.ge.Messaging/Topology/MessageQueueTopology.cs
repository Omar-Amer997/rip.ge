using RabbitMQ.Client;
using rip.ge.Messaging.Configuration;

namespace rip.ge.Messaging.Topology;

public static class MessageQueueTopology
{
    public static async Task DeclareAsync(
        IChannel channel,
        MessageQueueConfigurations configurations,
        CancellationToken cancellationToken = default)
    {
        var eventsExchange = configurations.ExchangeName;
        var deadLetterExchange = configurations.DeadLetterExchangeName;
        var queue = configurations.QueueName;
        var deadLetterQueue = configurations.DeadLetterQueueName;
        var routingKey = configurations.RoutingKey;

        await channel.ExchangeDeclareAsync(
            eventsExchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(
            deadLetterExchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = deadLetterExchange,
                ["x-dead-letter-routing-key"] = deadLetterQueue,
            },
            cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            deadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);

        await channel.QueueBindAsync(queue, eventsExchange, routingKey, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(deadLetterQueue, deadLetterExchange, deadLetterQueue, cancellationToken: cancellationToken);
    }
}
