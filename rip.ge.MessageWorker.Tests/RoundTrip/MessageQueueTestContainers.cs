using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace rip.ge.MessageWorker.Tests.RoundTrip;

public class MessageQueueTestContainers : IAsyncLifetime
{
    public RabbitMqContainer RabbitMq { get; } = new RabbitMqBuilder()
        .WithUsername("guest")
        .WithPassword("guest")
        .Build();

    public PostgreSqlContainer PostgreSql { get; } = new PostgreSqlBuilder()
        .WithDatabase("worker_testdb")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public int RabbitMqPort => RabbitMq.GetMappedPublicPort(RabbitMqBuilder.RabbitMqPort);

    public string PostgreSqlConnectionString => PostgreSql.GetConnectionString();

    public async Task InitializeAsync()
    {
        await RabbitMq.StartAsync();
        await PostgreSql.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await RabbitMq.DisposeAsync();
        await PostgreSql.DisposeAsync();
    }
}
