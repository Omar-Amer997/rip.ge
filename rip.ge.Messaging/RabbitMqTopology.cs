using RabbitMQ.Client;

namespace rip.ge.Messaging;

public static class RabbitMqTopology
{
    public const string EventsExchange = "rip.ge.events";
    public const string RetryExchange = "rip.ge.events.retry";
    public const string DeadLetterExchange = "rip.ge.events.dead";
    public const string UserSignedUpRoutingKey = "user.signed-up";
    public const string MessageProcessorQueue = "rip.ge.message-processor";
    public const string RetryQueue = "rip.ge.message-processor.retry";
    public const string DeadLetterQueue = "rip.ge.message-processor.dead";
    public const int RetryDelayMilliseconds = 5000;

    public static void Declare(IModel channel)
    {
        channel.ExchangeDeclare(EventsExchange, ExchangeType.Topic, durable: true);
        channel.ExchangeDeclare(RetryExchange, ExchangeType.Direct, durable: true);
        channel.ExchangeDeclare(DeadLetterExchange, ExchangeType.Fanout, durable: true);
        channel.QueueDeclare(MessageProcessorQueue, durable: true, exclusive: false, autoDelete: false);
        channel.QueueBind(MessageProcessorQueue, EventsExchange, UserSignedUpRoutingKey);

        var retryArguments = new Dictionary<string, object>
        {
            ["x-message-ttl"] = RetryDelayMilliseconds,
            ["x-dead-letter-exchange"] = EventsExchange,
            ["x-dead-letter-routing-key"] = UserSignedUpRoutingKey,
        };
        channel.QueueDeclare(RetryQueue, durable: true, exclusive: false, autoDelete: false, retryArguments);
        channel.QueueBind(RetryQueue, RetryExchange, UserSignedUpRoutingKey);
        channel.QueueDeclare(DeadLetterQueue, durable: true, exclusive: false, autoDelete: false);
        channel.QueueBind(DeadLetterQueue, DeadLetterExchange, string.Empty);
    }
}
