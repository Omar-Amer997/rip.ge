using Microsoft.EntityFrameworkCore;
using rip.ge.MessageWorker.Data.Entities;

namespace rip.ge.MessageWorker.Data;

public class ProcessedMessageDbContext(DbContextOptions<ProcessedMessageDbContext> options)
    : DbContext(options)
{
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();
    public DbSet<RegisteredUser> RegisteredUsers => Set<RegisteredUser>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<ProcessedMessage>().HasIndex(p => p.MessageId).IsUnique();
        builder.Entity<RegisteredUser>().HasIndex(p => p.UserId).IsUnique();
    }
}
