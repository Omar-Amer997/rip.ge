using rip.ge.Messaging.Worker.Consumers;

namespace rip.ge.Messaging.Worker.Tests.Idempotency;

public sealed class InMemoryIdempotencyStoreTests
{
    [Fact]
    public async Task TryMarkAsync_FirstCall_ReturnsTrue()
    {
        var store = new InMemoryIdempotencyStore();

        Assert.True(await store.TryMarkAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task TryMarkAsync_SecondCallWhileInFlight_ReturnsTrue_AllowingRetry()
    {
        var store = new InMemoryIdempotencyStore();
        var messageId = Guid.NewGuid();

        Assert.True(await store.TryMarkAsync(messageId));
        Assert.True(await store.TryMarkAsync(messageId));
    }

    [Fact]
    public async Task TryMarkAsync_AfterCompleteAsync_ReturnsFalse_DuplicateSkipped()
    {
        var store = new InMemoryIdempotencyStore();
        var messageId = Guid.NewGuid();

        Assert.True(await store.TryMarkAsync(messageId));
        await store.CompleteAsync(messageId);

        Assert.False(await store.TryMarkAsync(messageId));
    }

    [Fact]
    public async Task TryMarkAsync_DifferentMessageIds_AllReturnTrue()
    {
        var store = new InMemoryIdempotencyStore();

        Assert.True(await store.TryMarkAsync(Guid.NewGuid()));
        Assert.True(await store.TryMarkAsync(Guid.NewGuid()));
        Assert.True(await store.TryMarkAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task TryMarkAsync_ExpiredEntries_AreRemovedAndCanBeProcessedAgain()
    {
        var timeProvider = new ManualTimeProvider();
        var store = new InMemoryIdempotencyStore(
            retention: TimeSpan.FromMinutes(5),
            timeProvider: timeProvider);

        var messageId = Guid.NewGuid();
        Assert.True(await store.TryMarkAsync(messageId));
        await store.CompleteAsync(messageId);
        Assert.False(await store.TryMarkAsync(messageId));

        timeProvider.Advance(TimeSpan.FromMinutes(6));

        Assert.True(await store.TryMarkAsync(messageId));
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow += delta;
    }
}
