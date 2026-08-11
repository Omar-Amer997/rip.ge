using RabbitMQ.Client;
using rip.ge.Messaging.Contracts.Topology;
using rip.ge.Messaging.Worker.Consumers;

namespace rip.ge.Messaging.Worker.Tests;

public sealed class RetryPolicyTests
{
    [Fact]
    public void ShouldRetry_NullProperties_ReturnsTrue()
    {
        Assert.True(RetryPolicy.ShouldRetry(null, maxRetries: 3));
    }

    [Fact]
    public void ShouldRetry_NoXDeathHeader_ReturnsTrue()
    {
        Assert.True(RetryPolicy.ShouldRetry(new BasicProperties(), maxRetries: 3));
    }

    [Fact]
    public void ShouldRetry_RetryCountBelowMax_ReturnsTrue()
    {
        var properties = WithXDeath(MessagingTopology.MainQueueName, count: 2);

        Assert.True(RetryPolicy.ShouldRetry(properties, maxRetries: 3));
    }

    [Fact]
    public void ShouldRetry_RetryCountEqualsMax_ReturnsFalse()
    {
        var properties = WithXDeath(MessagingTopology.MainQueueName, count: 3);

        Assert.False(RetryPolicy.ShouldRetry(properties, maxRetries: 3));
    }

    [Fact]
    public void ShouldRetry_RetryCountAboveMax_ReturnsFalse()
    {
        var properties = WithXDeath(MessagingTopology.MainQueueName, count: 5);

        Assert.False(RetryPolicy.ShouldRetry(properties, maxRetries: 3));
    }

    [Fact]
    public void ShouldRetry_OnlyCountsMainQueueEntries()
    {
        var properties = new BasicProperties
        {
            Headers = new Dictionary<string, object?>
            {
                ["x-death"] = new List<object?>
                {
                    new Dictionary<string, object?>
                    {
                        ["queue"] = MessagingTopology.RetryQueueName,
                        ["count"] = 5L,
                    },
                    new Dictionary<string, object?>
                    {
                        ["queue"] = MessagingTopology.MainQueueName,
                        ["count"] = 1L,
                    },
                }
            }
        };

        Assert.True(RetryPolicy.ShouldRetry(properties, maxRetries: 3));
    }

    [Fact]
    public void ShouldRetry_MaxRetriesZero_ReturnsFalse()
    {
        Assert.False(RetryPolicy.ShouldRetry(null, maxRetries: 0));
    }

    [Fact]
    public void ShouldRetry_QueueNameArrivesAsByteArray_IsRecognized()
    {
        var properties = new BasicProperties
        {
            Headers = new Dictionary<string, object?>
            {
                ["x-death"] = new List<object?>
                {
                    new Dictionary<string, object?>
                    {
                        ["queue"] = System.Text.Encoding.UTF8.GetBytes(MessagingTopology.MainQueueName),
                        ["count"] = 2L,
                    }
                }
            }
        };

        Assert.True(RetryPolicy.ShouldRetry(properties, maxRetries: 3));
    }

    [Fact]
    public void ShouldRetry_QueueNameArrivesAsByteArray_EqualsMax_ReturnsFalse()
    {
        var properties = new BasicProperties
        {
            Headers = new Dictionary<string, object?>
            {
                ["x-death"] = new List<object?>
                {
                    new Dictionary<string, object?>
                    {
                        ["queue"] = System.Text.Encoding.UTF8.GetBytes(MessagingTopology.MainQueueName),
                        ["count"] = 3L,
                    }
                }
            }
        };

        Assert.False(RetryPolicy.ShouldRetry(properties, maxRetries: 3));
    }

    private static BasicProperties WithXDeath(string queue, long count) => new()
    {
        Headers = new Dictionary<string, object?>
        {
            ["x-death"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["queue"] = queue,
                    ["count"] = count,
                }
            }
        }
    };
}
