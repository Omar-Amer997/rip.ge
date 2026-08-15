namespace rip.ge.Messaging.Topology;

public static class QueueNames
{
    public const string EventsExchange = "rip.ge.events";           // topic, durable
    public const string DeadLetterExchange = "rip.ge.dlx";          // direct, durable
    public const string UserRegisteredQueue = "rip.ge.user.registered";
    public const string UserRegisteredDeadLetterQueue = "rip.ge.user.registered.dlq";
    public const string UserRegisteredRoutingKey = "user.registered";
}
