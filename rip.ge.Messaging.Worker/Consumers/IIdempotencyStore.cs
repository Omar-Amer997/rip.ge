namespace rip.ge.Messaging.Worker.Consumers;

/// <summary>
/// Deduplicates messages within a retention window. The consumer calls
/// <see cref="TryMarkAsync"/> before handling a delivery and
/// <see cref="CompleteAsync"/> after it succeeds. Retry redeliveries of an
/// unfinished message are allowed (still in-flight), while duplicates of an
/// already completed message are skipped.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>
    /// Returns true if the message should be processed (first delivery or a
    /// retry redelivery of an unfinished message); false if it was already
    /// completed successfully (duplicate).
    /// </summary>
    Task<bool> TryMarkAsync(Guid messageId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks the message as successfully processed so later duplicates are skipped.
    /// </summary>
    Task CompleteAsync(Guid messageId, CancellationToken cancellationToken = default);
}
