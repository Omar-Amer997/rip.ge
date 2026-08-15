using rip.ge.Messaging.Topology;

namespace rip.ge.Messaging.Configuration;

public class MessageQueueConfigurations
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "/";
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string ExchangeName { get; set; } = QueueNames.EventsExchange;
    public string DeadLetterExchangeName { get; set; } = QueueNames.DeadLetterExchange;
    public string QueueName { get; set; } = QueueNames.UserRegisteredQueue;
    public string DeadLetterQueueName { get; set; } = QueueNames.UserRegisteredDeadLetterQueue;
    public string RoutingKey { get; set; } = QueueNames.UserRegisteredRoutingKey;
    public int MaxRetryCount { get; set; } = 3;
    public int RetryBackoffMilliseconds { get; set; } = 1000;
    public ushort PrefetchCount { get; set; } = 10;
    public int ConnectionTimeoutSeconds { get; set; } = 10;
    public int RequestedHeartbeatSeconds { get; set; } = 30;
}
