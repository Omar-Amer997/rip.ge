using System.Collections;
using System.Text;
using RabbitMQ.Client;
using rip.ge.Messaging.Contracts.Topology;

namespace rip.ge.Messaging.Worker.Consumers;

/// <summary>
/// Decides whether a failed message should be retried based on the RabbitMQ
/// "x-death" header. The retry count accumulated for the main queue is compared
/// against the configured maximum; once exhausted the message is parked on the DLQ.
/// </summary>
public static class RetryPolicy
{
    private const string XDeathHeader = "x-death";
    private const string QueueKey = "queue";
    private const string CountKey = "count";

    public static bool ShouldRetry(IReadOnlyBasicProperties? properties, int maxRetries)
    {
        if (maxRetries <= 0)
            return false;

        if (properties?.Headers is null ||
            !properties.Headers.TryGetValue(XDeathHeader, out var xDeath) ||
            xDeath is null)
        {
            return true;
        }

        if (xDeath is not IEnumerable entries)
            return true;

        long retryCount = 0;
        foreach (var rawEntry in entries)
        {
            if (rawEntry is not IDictionary entry ||
                !Equals(NormalizeQueueName(entry[QueueKey]), MessagingTopology.MainQueueName) ||
                entry[CountKey] is null)
            {
                continue;
            }

            if (long.TryParse(Convert.ToString(entry[CountKey]), out var count))
                retryCount += count;
        }

        return retryCount < maxRetries;
    }

    private static string? NormalizeQueueName(object? value) => value switch
    {
        string name => name,
        byte[] bytes => Encoding.UTF8.GetString(bytes),
        _ => null,
    };
}
