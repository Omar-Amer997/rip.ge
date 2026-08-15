using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using rip.ge.Api.Tests.Stubs;
using rip.ge.Domain.Security.Interfaces;
using rip.ge.Infrastructure;
using rip.ge.Messaging.Publishing;

namespace rip.ge.Api.Tests;

public class ControllerTestsBase : IAsyncLifetime
{
    protected readonly ApiWebApplicationFactory Factory;
    protected readonly HttpClient Client;
    protected readonly VerificationTokenSenderStub VerificationTokenSenderStub;
    protected readonly MessageBusPublisherStub MessageBusPublisherStub;

    protected ControllerTestsBase(ApiWebApplicationFactory factory)
    {
        Factory = factory;
        Client = factory.CreateClient();
        VerificationTokenSenderStub =
            (VerificationTokenSenderStub?)Factory.Services.GetService<IVerificationTokenSender>()!;
        VerificationTokenSenderStub.Clear();
        MessageBusPublisherStub =
            (MessageBusPublisherStub?)Factory.Services.GetService<IMessageBusPublisher>()!;
        MessageBusPublisherStub.Clear();
    }

    private static async Task TruncateAllTablesAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var conn = db.Database.GetDbConnection();
        await conn.OpenAsync();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
        DO
        $func$
        BEGIN
            EXECUTE
            (SELECT 'TRUNCATE TABLE '
                || string_agg(format('%I.%I', schemaname, tablename), ', ')
                || ' RESTART IDENTITY CASCADE'
             FROM pg_tables
             WHERE schemaname = 'public'
            );
        END
        $func$;";
        await cmd.ExecuteNonQueryAsync();
    }

    public Task InitializeAsync() => TruncateAllTablesAsync(Factory.Services);

    public Task DisposeAsync() => Task.CompletedTask;
}
