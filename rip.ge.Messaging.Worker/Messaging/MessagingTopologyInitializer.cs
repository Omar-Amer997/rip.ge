using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using rip.ge.Messaging.Contracts.Configuration;
using rip.ge.Messaging.Contracts.Topology;

namespace rip.ge.Messaging.Worker.Messaging;

/// <summary>
/// Declares the RabbitMQ topology (exchanges, queues, bindings) idempotently.
/// Runs on worker start; RabbitMQ.Client's topology recovery re-runs these
/// declarations after a broker reconnect.
/// </summary>
public sealed class MessagingTopologyInitializer(IOptions<MessagingConfigurations> configurations)
{
    public async Task InitializeAsync(IChannel channel, CancellationToken cancellationToken = default)
    {
        var ttlMilliseconds = (long)TimeSpan
            .FromSeconds(configurations.Value.RetryQueueTtlSeconds)
            .TotalMilliseconds;

        await channel.ExchangeDeclareAsync(
            exchange: MessagingTopology.ExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            arguments: null,
            passive: false,
            noWait: false,
            cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            exchange: MessagingTopology.RetryExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            arguments: null,
            passive: false,
            noWait: false,
            cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            exchange: MessagingTopology.DeadLetterExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            arguments: null,
            passive: false,
            noWait: false,
            cancellationToken: cancellationToken);

        var mainQueueArguments = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = MessagingTopology.RetryExchangeName,
            ["x-dead-letter-routing-key"] = MessagingTopology.RoutingKey,
        };
        await channel.QueueDeclareAsync(
            queue: MessagingTopology.MainQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: mainQueueArguments,
            passive: false,
            noWait: false,
            cancellationToken: cancellationToken);

        var retryQueueArguments = new Dictionary<string, object?>
        {
            ["x-message-ttl"] = ttlMilliseconds,
            ["x-dead-letter-exchange"] = MessagingTopology.ExchangeName,
            ["x-dead-letter-routing-key"] = MessagingTopology.RoutingKey,
        };
        await channel.QueueDeclareAsync(
            queue: MessagingTopology.RetryQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: retryQueueArguments,
            passive: false,
            noWait: false,
            cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            queue: MessagingTopology.DeadLetterQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            passive: false,
            noWait: false,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            queue: MessagingTopology.MainQueueName,
            exchange: MessagingTopology.ExchangeName,
            routingKey: MessagingTopology.RoutingKey,
            arguments: null,
            noWait: false,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            queue: MessagingTopology.RetryQueueName,
            exchange: MessagingTopology.RetryExchangeName,
            routingKey: MessagingTopology.RetryRoutingKey,
            arguments: null,
            noWait: false,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            queue: MessagingTopology.DeadLetterQueueName,
            exchange: MessagingTopology.DeadLetterExchangeName,
            routingKey: MessagingTopology.DeadLetterRoutingKey,
            arguments: null,
            noWait: false,
            cancellationToken: cancellationToken);
    }
}
