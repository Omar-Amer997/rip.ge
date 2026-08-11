using rip.ge.Domain.Messaging.Interfaces;
using rip.ge.Messaging.Contracts.Messages;

namespace rip.ge.Api.Tests.Stubs;

/// <summary>
/// Captures published <see cref="UserRegisteredMessage"/> instances so tests
/// can assert on them without a broker.
/// </summary>
public sealed class UserRegisteredMessagePublisherStub : IUserRegisteredMessagePublisher
{
    private readonly List<UserRegisteredMessage> _published = [];

    public IReadOnlyList<UserRegisteredMessage> Published => _published;

    public Task PublishAsync(UserRegisteredMessage message, CancellationToken ct = default)
    {
        _published.Add(message);
        return Task.CompletedTask;
    }

    public void Clear() => _published.Clear();
}
