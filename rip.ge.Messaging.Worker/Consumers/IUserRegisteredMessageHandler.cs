using rip.ge.Messaging.Contracts.Messages;

namespace rip.ge.Messaging.Worker.Consumers;

/// <summary>
/// Handles a single <see cref="UserRegisteredMessage"/>. Implementations should
/// throw on failure so the consumer can apply the retry / dead-letter policy.
/// </summary>
public interface IUserRegisteredMessageHandler
{
    Task HandleAsync(UserRegisteredMessage message, CancellationToken cancellationToken = default);
}
