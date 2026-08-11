namespace rip.ge.Messaging.Contracts.Messages;

/// <summary>
/// Published by rip.ge.Api after a user signs up; consumed by rip.ge.Messaging.Worker.
/// </summary>
public record UserRegisteredMessage(
    Guid MessageId,
    Guid UserId,
    string Email,
    string UserName,
    string Name,
    DateTime OccurredAtUtc);
