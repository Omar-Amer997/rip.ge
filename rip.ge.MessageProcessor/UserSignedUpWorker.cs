using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using rip.ge.Messaging;

namespace rip.ge.MessageProcessor;

public sealed class UserSignedUpWorker(
    IOptions<MessagingOptions> options,
    ILogger<UserSignedUpWorker> logger) : BackgroundService
{
    private const int MaxRetries = 3;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Message processor connection failed; retrying shortly");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        var factory = RabbitMqPublisher.CreateFactory(options.Value);
        using var connection = factory.CreateConnection();
        using var channel = connection.CreateModel();
        RabbitMqTopology.Declare(channel);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.Received += async (_, delivery) => await HandleAsync(channel, delivery, stoppingToken);
        channel.BasicConsume(RabbitMqTopology.MessageProcessorQueue, autoAck: false, consumer);
        logger.LogInformation("Message processor is listening for {MessageType}", "user.signed-up");
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }

    private async Task HandleAsync(IModel channel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        try
        {
            var envelope = JsonSerializer.Deserialize<MessageEnvelope<UserSignedUpEvent>>(delivery.Body.Span, JsonOptions)
                           ?? throw new JsonException("Message envelope was empty.");
            await ProcessAsync(envelope.Payload, stoppingToken);
            lock (channel)
            {
                channel.BasicAck(delivery.DeliveryTag, multiple: false);
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to process {MessageType} message", delivery.BasicProperties.Type);
            HandleFailure(channel, delivery);
        }
    }

    private Task ProcessAsync(UserSignedUpEvent message, CancellationToken stoppingToken)
    {
        logger.LogInformation("Processed user.signed-up for user {UserId} ({Email})", message.UserId, message.Email);
        return Task.CompletedTask;
    }

    private static void HandleFailure(IModel channel, BasicDeliverEventArgs delivery)
    {
        var retryCount = ReadRetryCount(delivery.BasicProperties.Headers);
        var nextProperties = channel.CreateBasicProperties();
        nextProperties.Persistent = true;
        nextProperties.ContentType = delivery.BasicProperties.ContentType;
        nextProperties.Type = delivery.BasicProperties.Type;
        nextProperties.Headers = new Dictionary<string, object> { ["x-retry-count"] = retryCount + 1 };
        lock (channel)
        {
            if (retryCount < MaxRetries)
            {
                channel.BasicPublish(RabbitMqTopology.RetryExchange, RabbitMqTopology.UserSignedUpRoutingKey, nextProperties, delivery.Body.ToArray());
            }
            else
            {
                channel.BasicPublish(RabbitMqTopology.DeadLetterExchange, string.Empty, nextProperties, delivery.Body.ToArray());
            }
            channel.BasicAck(delivery.DeliveryTag, multiple: false);
        }
    }

    private static int ReadRetryCount(IDictionary<string, object>? headers)
    {
        if (headers is null || !headers.TryGetValue("x-retry-count", out var value))
            return 0;
        return value switch
        {
            int count => count,
            long count => checked((int)count),
            byte[] bytes when int.TryParse(Encoding.UTF8.GetString(bytes), out var count) => count,
            _ => 0,
        };
    }
}
