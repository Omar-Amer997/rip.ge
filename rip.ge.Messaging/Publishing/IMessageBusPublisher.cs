namespace rip.ge.Messaging.Publishing;

public interface IMessageBusPublisher
{
    Task PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : notnull;
}
