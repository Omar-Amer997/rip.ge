namespace rip.ge.Messaging.Contracts.Topology;

/// <summary>
/// Single source of truth for the RabbitMQ topology used by the producer
/// (rip.ge.Api) and the consumer (rip.ge.Messaging.Worker).
/// </summary>
public static class MessagingTopology
{
    public const string ExchangeName = "rip.ge.messages";
    public const string RetryExchangeName = "rip.ge.messages.retry";
    public const string DeadLetterExchangeName = "rip.ge.messages.dlx";
    public const string MainQueueName = "rip.ge.messages";
    public const string RetryQueueName = "rip.ge.messages.retry";
    public const string DeadLetterQueueName = "rip.ge.messages.dlq";
    public const string RoutingKey = "user.registered";
    public const string RetryRoutingKey = "user.registered";
    public const string DeadLetterRoutingKey = "user.registered.dlq";
}
