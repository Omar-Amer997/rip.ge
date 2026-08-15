namespace rip.ge.Messaging.Consuming;

public static class MessageDeliveryPolicy
{
    public const string RetryCountHeader = "x-retry-count";

    private const string XDeathHeader = "x-death";
    private const string CountKey = "count";

    public static int GetRedeliveryCount(IDictionary<string, object?>? headers)
    {
        if (headers is null)
            return 0;

        if (headers.TryGetValue(RetryCountHeader, out var retryCount) && retryCount is not null)
            return (int)Math.Max(0, Convert.ToInt64(retryCount));

        if (!headers.TryGetValue(XDeathHeader, out var value) || value is null)
            return 0;

        if (value is not IList<object?> entries)
            return 0;

        long total = 0;
        foreach (var entry in entries)
        {
            if (entry is IDictionary<string, object?> table && table.TryGetValue(CountKey, out var count))
                total += Convert.ToInt64(count);
        }

        return (int)Math.Min(total, int.MaxValue);
    }

    public static bool ShouldRetry(int redeliveryCount, int maxRetryCount)
        => redeliveryCount < maxRetryCount;
}
