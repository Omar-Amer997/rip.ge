namespace rip.ge.Messaging.Contracts;

public record UserRegistered(
    Guid UserId,
    string UserName,
    string Email,
    string Name,
    DateTimeOffset OccurredOn);
