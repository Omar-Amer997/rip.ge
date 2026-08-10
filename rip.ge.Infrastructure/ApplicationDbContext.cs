using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using rip.ge.Infrastructure.Identity;

namespace rip.ge.Infrastructure;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options)
{
    // Register your DbSet<T> properties here, e.g.:
    // public DbSet<MyEntity> MyEntities => Set<MyEntity>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder); // for Identity config

        // Configure your entities here, e.g.:
        // builder.Entity<MyEntity>(entity => { ... });
    }
}
