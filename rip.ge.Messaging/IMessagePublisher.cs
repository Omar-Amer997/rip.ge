namespace rip.ge.Messaging;

public interface IMessagePublisher
{
    Task PublishAsync<T>(string messageType, T payload, CancellationToken cancellationToken = default);
}
