using rip.ge.Messaging.Envelope;

namespace rip.ge.Messaging.Consuming;

public interface IMessageHandler
{
    string MessageType { get; }

    Task HandleAsync(MessageEnvelope envelope, CancellationToken cancellationToken);
}

public interface IMessageHandler<T> : IMessageHandler
{
    Task HandleAsync(MessageEnvelope envelope, T message, CancellationToken cancellationToken);

    async Task IMessageHandler.HandleAsync(MessageEnvelope envelope, CancellationToken cancellationToken)
    {
        var message = envelope.GetPayload<T>()
                      ?? throw new InvalidOperationException(
                          $"Failed to deserialize payload for message type {MessageType}");
        await HandleAsync(envelope, message, cancellationToken);
    }
}
