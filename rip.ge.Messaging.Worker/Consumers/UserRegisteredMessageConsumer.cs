using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using rip.ge.Infrastructure.Messaging.Services;
using rip.ge.Messaging.Contracts.Configuration;
using rip.ge.Messaging.Contracts.Messages;
using rip.ge.Messaging.Contracts.Topology;
using rip.ge.Messaging.Worker.Messaging;

namespace rip.ge.Messaging.Worker.Consumers;

/// <summary>
/// Background service that consumes <see cref="UserRegisteredMessage"/> from the
/// main queue. Pipeline: deserialize (poison -> DLQ) -> idempotency -> handle ->
/// ack / reject-for-retry / DLQ.
/// </summary>
public sealed class UserRegisteredMessageConsumer(
    RabbitMqChannelProvider channelProvider,
    MessagingTopologyInitializer topologyInitializer,
    IIdempotencyStore idempotencyStore,
    IServiceScopeFactory scopeFactory,
    IOptions<MessagingConfigurations> configurations,
    ILogger<UserRegisteredMessageConsumer> logger) : BackgroundService
{
    private readonly MessagingConfigurations _configurations = configurations.Value;
    private readonly TimeSpan _reconnectDelay = TimeSpan.FromSeconds(5);

    private IChannel? _channel;
    private AsyncEventingBasicConsumer? _consumer;

    public bool IsConsuming { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _channel = await channelProvider.GetChannelAsync(stoppingToken);
                await topologyInitializer.InitializeAsync(_channel, stoppingToken);
                await _channel.BasicQosAsync(
                    prefetchSize: 0,
                    prefetchCount: 1,
                    global: false,
                    cancellationToken: stoppingToken);

                _consumer = new AsyncEventingBasicConsumer(_channel);
                _consumer.ReceivedAsync += OnMessageAsync;
                _consumer.ShutdownAsync += (_, _) =>
                {
                    IsConsuming = false;
                    return Task.CompletedTask;
                };

                await _channel.BasicConsumeAsync(
                    queue: MessagingTopology.MainQueueName,
                    autoAck: false,
                    consumerTag: string.Empty,
                    noLocal: false,
                    exclusive: false,
                    arguments: null,
                    consumer: _consumer,
                    cancellationToken: stoppingToken);

                IsConsuming = true;
                logger.LogInformation(
                    "Consuming {MessageType} from queue {Queue}",
                    nameof(UserRegisteredMessage), MessagingTopology.MainQueueName);

                while (!stoppingToken.IsCancellationRequested)
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                IsConsuming = false;
                logger.LogError(ex, "Consumer failed; reconnecting in {ReconnectDelay}", _reconnectDelay);
                try
                {
                    await Task.Delay(_reconnectDelay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        IsConsuming = false;
        await base.StopAsync(cancellationToken);

        if (_consumer is not null)
            _consumer.ReceivedAsync -= OnMessageAsync;

        _channel?.Dispose();
        _channel = null;
    }

    private async Task OnMessageAsync(object? sender, BasicDeliverEventArgs delivery)
    {
        var properties = delivery.BasicProperties;
        var amqpMessageId = properties?.MessageId ?? "unknown";

        try
        {
            // 1. Deserialize; poison messages (malformed/unparseable) go straight to DLQ.
            UserRegisteredMessage message;
            try
            {
                message = JsonSerializer.Deserialize<UserRegisteredMessage>(delivery.Body.Span)
                          ?? throw new JsonException("Message body deserialized to null.");
            }
            catch (Exception ex)
            {
                logger.LogError(ex,
                    "Poison message {AmqpMessageId} could not be deserialized; routing to {DeadLetterQueue}",
                    amqpMessageId, MessagingTopology.DeadLetterQueueName);
                await SendToDeadLetterQueueAsync(delivery);
                return;
            }

            logger.LogDebug("Received {MessageType} {MessageId} for user {UserId}",
                nameof(UserRegisteredMessage), message.MessageId, message.UserId);

            // 2. Idempotency: skip messages that were already completed.
            if (!await idempotencyStore.TryMarkAsync(message.MessageId, CancellationToken.None))
            {
                logger.LogInformation("Duplicate message {MessageId}; acking and skipping.", message.MessageId);
                await AckAsync(delivery.DeliveryTag);
                return;
            }

            // 3. Handle; on success mark completed and ack.
            try
            {
                using var scope = scopeFactory.CreateScope();
                var handler = scope.ServiceProvider.GetRequiredService<IUserRegisteredMessageHandler>();
                await handler.HandleAsync(message, CancellationToken.None);

                await idempotencyStore.CompleteAsync(message.MessageId, CancellationToken.None);
                await AckAsync(delivery.DeliveryTag);

                logger.LogInformation("Processed {MessageType} {MessageId} for user {UserId}",
                    nameof(UserRegisteredMessage), message.MessageId, message.UserId);
            }
            catch (Exception ex)
            {
                // 4. Transient failure: retry via the TTL + dead-letter topology.
                if (RetryPolicy.ShouldRetry(properties, _configurations.MaxRetries))
                {
                    logger.LogWarning(ex,
                        "Handling of {MessageId} failed; rejecting for retry via {RetryQueue}.",
                        message.MessageId, MessagingTopology.RetryQueueName);
                    await RejectForRetryAsync(delivery.DeliveryTag);
                }
                else
                {
                    // 5. Retries exhausted -> park on the DLQ and ack the original.
                    logger.LogError(ex,
                        "Retries exhausted for {MessageId}; routing to {DeadLetterQueue}.",
                        message.MessageId, MessagingTopology.DeadLetterQueueName);
                    await SendToDeadLetterQueueAsync(delivery);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Unexpected error processing message {AmqpMessageId}; rejecting for redelivery.",
                amqpMessageId);
            await RejectForRetryAsync(delivery.DeliveryTag);
        }
    }

    private ValueTask AckAsync(ulong deliveryTag) =>
        _channel!.BasicAckAsync(deliveryTag, multiple: false, cancellationToken: CancellationToken.None);

    private ValueTask RejectForRetryAsync(ulong deliveryTag) =>
        _channel!.BasicRejectAsync(deliveryTag, requeue: false, cancellationToken: CancellationToken.None);

    private async Task SendToDeadLetterQueueAsync(BasicDeliverEventArgs delivery)
    {
        var channel = _channel!;
        var properties = delivery.BasicProperties;

        var body = delivery.Body.ToArray();
        var dlqProperties = new BasicProperties
        {
            MessageId = properties?.MessageId,
            ContentType = properties?.ContentType ?? "application/json",
            DeliveryMode = properties?.DeliveryMode ?? DeliveryModes.Persistent,
            Headers = properties?.Headers is not null
                ? new Dictionary<string, object?>(properties.Headers)
                : null,
        };

        await channel.BasicPublishAsync(
            exchange: MessagingTopology.DeadLetterExchangeName,
            routingKey: MessagingTopology.DeadLetterRoutingKey,
            mandatory: false,
            basicProperties: dlqProperties,
            body: body,
            cancellationToken: CancellationToken.None);

        await AckAsync(delivery.DeliveryTag);

        logger.LogInformation("Routed message {MessageId} to {DeadLetterQueue}",
            properties?.MessageId ?? "unknown", MessagingTopology.DeadLetterQueueName);
    }
}
