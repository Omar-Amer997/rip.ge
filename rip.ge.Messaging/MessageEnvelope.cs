namespace rip.ge.Messaging;

public sealed record MessageEnvelope<T>(
    string MessageType,
    Guid MessageId,
    DateTimeOffset OccurredAtUtc,
    T Payload);
