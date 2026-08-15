using Microsoft.EntityFrameworkCore;
using rip.ge.Messaging.Consuming;

namespace rip.ge.MessageWorker.Data;

public sealed class ProcessedMessageStore(ProcessedMessageDbContext db) : IProcessedMessageStore
{
    public Task<bool> IsProcessedAsync(Guid messageId, CancellationToken cancellationToken)
        => db.ProcessedMessages.AnyAsync(p => p.MessageId == messageId, cancellationToken);
}
