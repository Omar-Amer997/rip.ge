using System.Text.Json;
using rip.ge.Messaging;

namespace rip.ge.Api.Tests.Messaging;

public class MessageContractTests
{
    [Fact]
    public void UserSignedUpEnvelope_RoundTripsThroughJson()
    {
        var message = new MessageEnvelope<UserSignedUpEvent>(
            "user.signed-up",
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            new UserSignedUpEvent(Guid.NewGuid(), "user@example.com", "user", "Example User"));

        var json = JsonSerializer.Serialize(message, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var restored = JsonSerializer.Deserialize<MessageEnvelope<UserSignedUpEvent>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.NotNull(restored);
        Assert.Equal(message.MessageType, restored.MessageType);
        Assert.Equal(message.MessageId, restored.MessageId);
        Assert.Equal(message.Payload, restored.Payload);
    }
}
