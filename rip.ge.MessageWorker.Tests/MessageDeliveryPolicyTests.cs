using rip.ge.Messaging.Consuming;

namespace rip.ge.MessageWorker.Tests;

public class MessageDeliveryPolicyTests
{
    [Fact]
    public void GetRedeliveryCount_NoHeaders_ReturnsZero()
    {
        Assert.Equal(0, MessageDeliveryPolicy.GetRedeliveryCount(null));
        Assert.Equal(0, MessageDeliveryPolicy.GetRedeliveryCount(new Dictionary<string, object?>()));
    }

    [Fact]
    public void GetRedeliveryCount_WithXDeath_ReturnsSumOfCounts()
    {
        var headers = new Dictionary<string, object?>
        {
            ["x-death"] = new List<object?>
            {
                new Dictionary<string, object?> { ["count"] = 2L },
                new Dictionary<string, object?> { ["count"] = 1L },
            },
        };

        Assert.Equal(3, MessageDeliveryPolicy.GetRedeliveryCount(headers));
    }

    [Fact]
    public void ShouldRetry_TrueWhenBelowMax()
    {
        Assert.True(MessageDeliveryPolicy.ShouldRetry(0, 3));
        Assert.True(MessageDeliveryPolicy.ShouldRetry(2, 3));
    }

    [Fact]
    public void ShouldRetry_FalseWhenAtOrAboveMax()
    {
        Assert.False(MessageDeliveryPolicy.ShouldRetry(3, 3));
        Assert.False(MessageDeliveryPolicy.ShouldRetry(5, 3));
    }
}
