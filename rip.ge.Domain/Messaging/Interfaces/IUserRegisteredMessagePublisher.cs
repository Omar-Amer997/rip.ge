using rip.ge.Messaging.Contracts.Messages;

namespace rip.ge.Domain.Messaging.Interfaces;

/// <summary>
/// Publishes <see cref="UserRegisteredMessage"/> to the message broker.
/// Implementations must swallow broker failures so callers (e.g. signup)
/// never fail because of a broker outage.
/// </summary>
public interface IUserRegisteredMessagePublisher
{
    Task PublishAsync(UserRegisteredMessage message, CancellationToken ct = default);
}
