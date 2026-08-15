using System.Text.Json;
using rip.ge.Messaging.Envelope;

namespace rip.ge.Messaging.Serialization;

public static class MessageSerializer
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web);

    public static byte[] Serialize(MessageEnvelope envelope)
        => JsonSerializer.SerializeToUtf8Bytes(envelope, Options);

    public static MessageEnvelope? Deserialize(ReadOnlyMemory<byte> body)
        => JsonSerializer.Deserialize<MessageEnvelope>(body.Span, Options);

    public static MessageEnvelope Wrap<T>(T message, string messageType)
    {
        var payload = JsonSerializer.SerializeToElement(message, Options);
        return new MessageEnvelope(Guid.NewGuid(), messageType, DateTimeOffset.UtcNow, payload);
    }
}
