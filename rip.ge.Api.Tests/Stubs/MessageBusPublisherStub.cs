using rip.ge.Messaging.Publishing;

namespace rip.ge.Api.Tests.Stubs;

public class MessageBusPublisherStub : IMessageBusPublisher
{
    public List<object> Published { get; } = new();

    public Task PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : notnull
    {
        Published.Add(message!);
        return Task.CompletedTask;
    }

    public void Clear() => Published.Clear();
}
