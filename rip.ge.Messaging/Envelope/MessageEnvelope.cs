using System.Text.Json;
using rip.ge.Messaging.Serialization;

namespace rip.ge.Messaging.Envelope;

public sealed record MessageEnvelope(
    Guid MessageId,
    string MessageType,
    DateTimeOffset OccurredOn,
    JsonElement Payload)
{
    public T? GetPayload<T>() => Payload.Deserialize<T>(MessageSerializer.Options);
}
