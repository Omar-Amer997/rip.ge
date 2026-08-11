using System.Collections.Concurrent;

namespace rip.ge.Messaging.Worker.Consumers;

/// <summary>
/// In-memory <see cref="IIdempotencyStore"/> backed by a
/// <see cref="ConcurrentDictionary{TKey,TValue}"/> with TTL-based expiry.
/// Deduplicates within a single process for a retention window (1 hour by
/// default). Multi-instance deployments should replace this with a shared store
/// (Redis/DB); see docs/messaging/README.md.
/// </summary>
public sealed class InMemoryIdempotencyStore(
    TimeSpan? retention = null,
    TimeProvider? timeProvider = null) : IIdempotencyStore
{
    private readonly TimeSpan _retention = retention ?? TimeSpan.FromHours(1);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly ConcurrentDictionary<Guid, Entry> _processed = new();

    public Task<bool> TryMarkAsync(Guid messageId, CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        RemoveExpired(now);

        var (_, completed) = _processed.GetOrAdd(messageId, _ => new Entry(now + _retention, Completed: false));
        return Task.FromResult(!completed);
    }

    public Task CompleteAsync(Guid messageId, CancellationToken cancellationToken = default)
    {
        if (_processed.TryGetValue(messageId, out _))
            _processed[messageId] = new Entry(_timeProvider.GetUtcNow() + _retention, Completed: true);

        return Task.CompletedTask;
    }

    public int Count => _processed.Count;

    private void RemoveExpired(DateTimeOffset now)
    {
        foreach (var (messageId, entry) in _processed)
        {
            if (entry.ExpiresAt <= now)
                _processed.TryRemove(messageId, out _);
        }
    }

    private sealed record Entry(DateTimeOffset ExpiresAt, bool Completed);
}
