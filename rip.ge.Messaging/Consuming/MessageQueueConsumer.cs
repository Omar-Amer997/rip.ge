using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using rip.ge.Messaging.Configuration;
using rip.ge.Messaging.Connection;
using rip.ge.Messaging.Envelope;
using rip.ge.Messaging.Serialization;
using rip.ge.Messaging.Topology;

namespace rip.ge.Messaging.Consuming;

public sealed class MessageQueueConsumer(
    ILogger<MessageQueueConsumer> logger,
    MessageQueueConnection connection,
    IOptions<MessageQueueConfigurations> options,
    IServiceScopeFactory scopeFactory) : BackgroundService
{
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    private readonly MessageQueueConfigurations _config = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConnectAndConsumeAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Message queue connection lost; reconnecting in {ReconnectDelaySeconds} seconds",
                    ReconnectDelay.TotalSeconds);
                try
                {
                    await Task.Delay(ReconnectDelay, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private async Task ConnectAndConsumeAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Connecting to message queue at {Host}:{Port}", _config.Host, _config.Port);

        await using var channel = await connection.CreateChannelAsync(stoppingToken);
        await MessageQueueTopology.DeclareAsync(channel, _config, stoppingToken);
        await channel.BasicQosAsync(0, _config.PrefetchCount, false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, args) => HandleMessageAsync(channel, args, stoppingToken);

        await channel.BasicConsumeAsync(
            _config.QueueName,
            autoAck: false,
            consumerTag: string.Empty,
            noLocal: false,
            exclusive: false,
            arguments: null,
            consumer,
            stoppingToken);

        logger.LogInformation("Consuming messages from queue {QueueName}", _config.QueueName);

        var blockUntilShutdown = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        stoppingToken.Register(() => blockUntilShutdown.TrySetCanceled(stoppingToken));
        channel.ChannelShutdownAsync += (_, _) =>
        {
            blockUntilShutdown.TrySetResult();
            return Task.CompletedTask;
        };

        await blockUntilShutdown.Task;
    }

    private async Task HandleMessageAsync(IChannel channel, BasicDeliverEventArgs args, CancellationToken cancellationToken)
    {
        var envelope = await DeserializeEnvelope(channel, args, cancellationToken);
        if (envelope is null)
            return;

        using var scope = scopeFactory.CreateScope();
        var handlers = scope.ServiceProvider.GetRequiredService<IEnumerable<IMessageHandler>>();
        var processedMessageStore = scope.ServiceProvider.GetRequiredService<IProcessedMessageStore>();

        var handler = handlers.FirstOrDefault(h => h.MessageType == envelope.MessageType);
        if (handler is null)
        {
            logger.LogWarning("No handler for message type {MessageType}; routing to dead-letter queue", envelope.MessageType);
            await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false, cancellationToken);
            return;
        }

        logger.LogInformation("Received {MessageType} message {MessageId}", envelope.MessageType, envelope.MessageId);

        if (await processedMessageStore.IsProcessedAsync(envelope.MessageId, cancellationToken))
        {
            logger.LogInformation("Duplicate message {MessageId} ignored", envelope.MessageId);
            await channel.BasicAckAsync(args.DeliveryTag, multiple: false, cancellationToken);
            return;
        }

        try
        {
            await handler.HandleAsync(envelope, cancellationToken);
            await channel.BasicAckAsync(args.DeliveryTag, multiple: false, cancellationToken);
            logger.LogInformation("Handled {MessageType} message {MessageId}", envelope.MessageType, envelope.MessageId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var deliveryCount = MessageDeliveryPolicy.GetRedeliveryCount(args.BasicProperties.Headers);
            if (MessageDeliveryPolicy.ShouldRetry(deliveryCount, _config.MaxRetryCount))
            {
                logger.LogWarning(ex,
                    "Handler failed for {MessageType} message {MessageId} (redelivery {DeliveryCount}); scheduling retry",
                    envelope.MessageType, envelope.MessageId, deliveryCount);
                await Task.Delay(_config.RetryBackoffMilliseconds * (deliveryCount + 1), cancellationToken);
                await RepublishForRetryAsync(channel, args, deliveryCount + 1, cancellationToken);
                await channel.BasicAckAsync(args.DeliveryTag, multiple: false, cancellationToken);
            }
            else
            {
                logger.LogError(ex,
                    "Handler failed for {MessageType} message {MessageId} after {DeliveryCount} redeliveries; moving to dead-letter queue",
                    envelope.MessageType, envelope.MessageId, deliveryCount);
                await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false, cancellationToken);
            }
        }
    }

    private async Task RepublishForRetryAsync(
        IChannel channel, BasicDeliverEventArgs args, int retryCount, CancellationToken cancellationToken)
    {
        var headers = new Dictionary<string, object?>();
        if (args.BasicProperties.Headers is not null)
        {
            foreach (var (key, value) in args.BasicProperties.Headers)
            {
                if (!string.Equals(key, "x-death", StringComparison.Ordinal))
                    headers[key] = value;
            }
        }

        headers[MessageDeliveryPolicy.RetryCountHeader] = retryCount;

        var properties = new BasicProperties
        {
            ContentType = args.BasicProperties.ContentType ?? "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = args.BasicProperties.MessageId,
            Type = args.BasicProperties.Type,
            Timestamp = args.BasicProperties.Timestamp,
            Headers = headers,
        };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: _config.QueueName,
            mandatory: false,
            properties,
            args.Body,
            cancellationToken);
    }

    private async Task<MessageEnvelope?> DeserializeEnvelope(
        IChannel channel, BasicDeliverEventArgs args, CancellationToken cancellationToken)
    {
        try
        {
            var envelope = MessageSerializer.Deserialize(args.Body);
            if (envelope is null)
            {
                logger.LogError("Failed to deserialize message {DeliveryTag}; routing to dead-letter queue", args.DeliveryTag);
                await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false, cancellationToken);
            }
            return envelope;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to deserialize message {DeliveryTag}; routing to dead-letter queue", args.DeliveryTag);
            await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false, cancellationToken);
            return null;
        }
    }
}
