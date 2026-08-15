namespace rip.ge.Messaging.Consuming;

public interface IProcessedMessageStore
{
    Task<bool> IsProcessedAsync(Guid messageId, CancellationToken cancellationToken);
}
