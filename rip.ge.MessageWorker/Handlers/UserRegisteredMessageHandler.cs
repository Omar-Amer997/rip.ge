using Microsoft.EntityFrameworkCore;
using Npgsql;
using rip.ge.Messaging;
using rip.ge.Messaging.Consuming;
using rip.ge.Messaging.Contracts;
using rip.ge.Messaging.Envelope;
using rip.ge.MessageWorker.Data;
using rip.ge.MessageWorker.Data.Entities;

namespace rip.ge.MessageWorker.Handlers;

public sealed class UserRegisteredMessageHandler(
    ProcessedMessageDbContext db,
    ILogger<UserRegisteredMessageHandler> logger) : IMessageHandler<UserRegistered>
{
    public string MessageType => MessageTypes.UserRegistered;

    public async Task HandleAsync(MessageEnvelope envelope, UserRegistered message, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (await db.ProcessedMessages.AnyAsync(pm => pm.MessageId == envelope.MessageId, cancellationToken))
        {
            logger.LogInformation("Duplicate message {MessageId} ignored", envelope.MessageId);
            await transaction.RollbackAsync(cancellationToken);
            return;
        }

        db.RegisteredUsers.Add(new RegisteredUser
        {
            Id = Guid.NewGuid(),
            UserId = message.UserId,
            UserName = message.UserName,
            Email = message.Email,
            Name = message.Name,
            RegisteredAt = message.OccurredOn,
        });

        db.ProcessedMessages.Add(new ProcessedMessage
        {
            Id = Guid.NewGuid(),
            MessageId = envelope.MessageId,
            MessageType = envelope.MessageType,
            ProcessedAt = DateTimeOffset.UtcNow,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            logger.LogInformation(
                "Persisted projection for {MessageType} message {MessageId}",
                envelope.MessageType, envelope.MessageId);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogInformation("Duplicate message {MessageId} ignored", envelope.MessageId);
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
