using rip.ge.Messaging.Contracts.Topology;

namespace rip.ge.Messaging.Contracts.Configuration;

public class MessagingConfigurations
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string Username { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public string Exchange { get; set; } = MessagingTopology.ExchangeName;
    public string RoutingKey { get; set; } = MessagingTopology.RoutingKey;
    public int RetryQueueTtlSeconds { get; set; } = 30;
    public int MaxRetries { get; set; } = 3;
}
