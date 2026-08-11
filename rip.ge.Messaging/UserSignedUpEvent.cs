namespace rip.ge.Messaging;

public sealed record UserSignedUpEvent(
    Guid UserId,
    string Email,
    string Username,
    string Name);
