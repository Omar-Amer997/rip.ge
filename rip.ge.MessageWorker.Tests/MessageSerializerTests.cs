using rip.ge.Messaging;
using rip.ge.Messaging.Contracts;
using rip.ge.Messaging.Serialization;

namespace rip.ge.MessageWorker.Tests;

public class MessageSerializerTests
{
    [Fact]
    public void SerializeDeserialize_RoundTripsEnvelope()
    {
        var occurredOn = new DateTimeOffset(2026, 8, 13, 12, 0, 0, TimeSpan.Zero);
        var message = new UserRegistered(
            Guid.NewGuid(),
            "testuser",
            "testuser@rip.ge",
            "Test User",
            occurredOn);

        var envelope = MessageSerializer.Wrap(message, MessageTypes.UserRegistered);
        var bytes = MessageSerializer.Serialize(envelope);

        var deserialized = MessageSerializer.Deserialize(bytes);

        Assert.NotNull(deserialized);
        Assert.Equal(envelope.MessageId, deserialized.MessageId);
        Assert.Equal(envelope.MessageType, deserialized.MessageType);
        Assert.Equal(envelope.OccurredOn, deserialized.OccurredOn);

        var payload = deserialized.GetPayload<UserRegistered>();
        Assert.NotNull(payload);
        Assert.Equal(message.UserId, payload.UserId);
        Assert.Equal(message.UserName, payload.UserName);
        Assert.Equal(message.Email, payload.Email);
        Assert.Equal(message.Name, payload.Name);
        Assert.Equal(message.OccurredOn, payload.OccurredOn);
    }
}
