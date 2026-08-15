using System.Text.Json;
using EvolveDb;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using rip.ge.Messaging;
using rip.ge.Messaging.Configuration;
using rip.ge.Messaging.Connection;
using rip.ge.Messaging.Consuming;
using rip.ge.Messaging.Contracts;
using rip.ge.Messaging.DependencyInjection;
using rip.ge.Messaging.Envelope;
using rip.ge.Messaging.Publishing;
using rip.ge.Messaging.Serialization;
using rip.ge.Messaging.Topology;
using rip.ge.MessageWorker.Data;
using rip.ge.MessageWorker.Handlers;
using Testcontainers.RabbitMq;

namespace rip.ge.MessageWorker.Tests.RoundTrip;

public class UserRegisteredRoundTripTests(MessageQueueTestContainers fixture)
    : IClassFixture<MessageQueueTestContainers>
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Publish_Consumes_And_PersistsProjection()
    {
        var userId = Guid.NewGuid();
        var occurredOn = new DateTimeOffset(2026, 8, 13, 10, 0, 0, TimeSpan.Zero);
        var message = new UserRegistered(userId, "alice", "alice@example.com", "Alice", occurredOn);

        var host = await CreateHostAsync(fixture);
        try
        {
            var processedBefore = await CountProcessedMessagesAsync(host);

            var publisher = host.Services.GetRequiredService<IMessageBusPublisher>();
            await publisher.PublishAsync(message);

            await WaitUntilAsync(() => RegisteredUserExistsAsync(host, userId));

            var (registeredUser, processedMessages, processedAfter) = await WithDbContextAsync(host, async db =>
            {
                var user = await db.RegisteredUsers.SingleAsync(u => u.UserId == userId);
                var processed = await db.ProcessedMessages.ToListAsync();
                return (user, processed, processed.Count);
            });

            Assert.Equal(message.UserName, registeredUser.UserName);
            Assert.Equal(message.Email, registeredUser.Email);
            Assert.Equal(message.Name, registeredUser.Name);
            Assert.Equal(message.OccurredOn, registeredUser.RegisteredAt);
            Assert.Equal(processedBefore + 1, processedAfter);

            var processedMessage = processedMessages.Single(p => p.MessageType == MessageTypes.UserRegistered);
            Assert.NotEqual(Guid.Empty, processedMessage.MessageId);
        }
        finally
        {
            await host.StopAsync();
            host.Dispose();
        }
    }

    [Fact]
    public async Task DuplicatePublish_IsProcessedOnce()
    {
        var messageId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var occurredOn = new DateTimeOffset(2026, 8, 13, 11, 0, 0, TimeSpan.Zero);
        var message = new UserRegistered(userId, "bob", "bob@example.com", "Bob", occurredOn);
        var envelope = new MessageEnvelope(
            messageId,
            MessageTypes.UserRegistered,
            occurredOn,
            JsonSerializer.SerializeToElement(message, MessageSerializer.Options));

        var host = await CreateHostAsync(fixture);
        try
        {
            await PublishEnvelopeAsync(host, envelope);
            await WaitUntilAsync(() => ProcessedMessageExistsAsync(host, messageId));

            await using (var scope = host.Services.CreateAsyncScope())
            {
                var handler = scope.ServiceProvider.GetRequiredService<IMessageHandler>();
                await handler.HandleAsync(envelope, CancellationToken.None);
            }

            var (registeredUserCount, processedMessageCount) = await WithDbContextAsync(host, async db => (
                await db.RegisteredUsers.CountAsync(u => u.UserId == userId),
                await db.ProcessedMessages.CountAsync(p => p.MessageId == messageId)));

            Assert.Equal(1, registeredUserCount);
            Assert.Equal(1, processedMessageCount);
        }
        finally
        {
            await host.StopAsync();
            host.Dispose();
        }
    }

    [Fact]
    public async Task HandlerThrows_MovesToDeadLetterQueue()
    {
        var invocationCounter = new[] { 0 };
        var occurredOn = new DateTimeOffset(2026, 8, 13, 12, 0, 0, TimeSpan.Zero);
        var message = new UserRegistered(Guid.NewGuid(), "carol", "carol@example.com", "Carol", occurredOn);

        var host = await CreateHostAsync(fixture, services =>
        {
            services.RemoveAll<IMessageHandler>();
            services.AddScoped<IMessageHandler>(_ => new ThrowingUserRegisteredHandler(invocationCounter));
        });
        try
        {
            var config = host.Services.GetRequiredService<IOptions<MessageQueueConfigurations>>().Value;

            var publisher = host.Services.GetRequiredService<IMessageBusPublisher>();
            await publisher.PublishAsync(message);

            var dlqMessage = await WaitUntilAsync(() => GetFromQueueAsync(host, config.DeadLetterQueueName));

            Assert.NotNull(dlqMessage);
            Assert.Equal(3, Convert.ToInt32(dlqMessage!.BasicProperties.Headers!["x-retry-count"]));
            Assert.Equal(config.MaxRetryCount + 1, invocationCounter[0]);

            var sourceMessage = await GetFromQueueAsync(host, config.QueueName);
            Assert.Null(sourceMessage);
        }
        finally
        {
            await host.StopAsync();
            host.Dispose();
        }
    }

    private static async Task<IHost> CreateHostAsync(
        MessageQueueTestContainers fixture, Action<IServiceCollection>? configureServices = null)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MessageQueue:Host"] = fixture.RabbitMq.Hostname,
            ["MessageQueue:Port"] = fixture.RabbitMq.GetMappedPublicPort(RabbitMqBuilder.RabbitMqPort).ToString(),
            ["MessageQueue:VirtualHost"] = "/",
            ["MessageQueue:UserName"] = "guest",
            ["MessageQueue:Password"] = "guest",
            ["MessageQueue:MaxRetryCount"] = "3",
            ["MessageQueue:RetryBackoffMilliseconds"] = "50",
            ["MessageQueue:PrefetchCount"] = "10",
            ["MessageQueue:ConnectionTimeoutSeconds"] = "10",
            ["MessageQueue:RequestedHeartbeatSeconds"] = "30",
        });

        builder.Services.AddMessageQueue(builder.Configuration);
        builder.Services.AddDbContext<ProcessedMessageDbContext>(options =>
            options.UseNpgsql(fixture.PostgreSqlConnectionString, o => o.UseRelationalNulls())
                .UseSnakeCaseNamingConvention());
        builder.Services.AddScoped<IProcessedMessageStore, ProcessedMessageStore>();
        builder.Services.AddScoped<IMessageHandler, UserRegisteredMessageHandler>();
        builder.Services.AddHostedService<MessageQueueConsumer>();
        configureServices?.Invoke(builder.Services);

        var host = builder.Build();

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ProcessedMessageDbContext>();
            var evolve = new Evolve(db.Database.GetDbConnection(), _ => { })
            {
                Locations = [Path.Combine(AppContext.BaseDirectory, "Migrations")],
                IsEraseDisabled = true,
            };
            evolve.Migrate();
            await db.Database.EnsureCreatedAsync();
        }

        await host.StartAsync();
        return host;
    }

    private static async Task PublishEnvelopeAsync(IHost host, MessageEnvelope envelope)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var connection = scope.ServiceProvider.GetRequiredService<MessageQueueConnection>();
        var config = scope.ServiceProvider.GetRequiredService<IOptions<MessageQueueConfigurations>>().Value;
        await using var channel = await connection.CreateChannelAsync();
        await MessageQueueTopology.DeclareAsync(channel, config);

        var properties = new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = envelope.MessageId.ToString(),
            Type = envelope.MessageType,
        };

        await channel.BasicPublishAsync(
            config.ExchangeName,
            config.RoutingKey,
            mandatory: false,
            properties,
            MessageSerializer.Serialize(envelope));
    }

    private static async Task<BasicGetResult?> GetFromQueueAsync(IHost host, string queueName)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var connection = scope.ServiceProvider.GetRequiredService<MessageQueueConnection>();
        await using var channel = await connection.CreateChannelAsync();
        return await channel.BasicGetAsync(queueName, autoAck: true);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
                return;
            await Task.Delay(200);
        }

        throw new TimeoutException("Timed out waiting for condition.");
    }

    private static async Task<T> WaitUntilAsync<T>(Func<Task<T?>> getValue, TimeSpan? timeout = null)
        where T : class
    {
        var deadline = DateTime.UtcNow + (timeout ?? DefaultTimeout);
        while (DateTime.UtcNow < deadline)
        {
            var value = await getValue();
            if (value is not null)
                return value;
            await Task.Delay(200);
        }

        throw new TimeoutException($"Timed out waiting for a value of type {typeof(T).Name}.");
    }

    private static async Task<T> WithDbContextAsync<T>(IHost host, Func<ProcessedMessageDbContext, Task<T>> action)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ProcessedMessageDbContext>();
        return await action(db);
    }

    private static Task<bool> RegisteredUserExistsAsync(IHost host, Guid userId)
        => WithDbContextAsync(host, db => db.RegisteredUsers.AnyAsync(u => u.UserId == userId));

    private static Task<bool> ProcessedMessageExistsAsync(IHost host, Guid messageId)
        => WithDbContextAsync(host, db => db.ProcessedMessages.AnyAsync(p => p.MessageId == messageId));

    private static Task<int> CountProcessedMessagesAsync(IHost host)
        => WithDbContextAsync(host, db => db.ProcessedMessages.CountAsync());

    private sealed class ThrowingUserRegisteredHandler(int[] invocationCounter) : IMessageHandler
    {
        public string MessageType => MessageTypes.UserRegistered;

        public Task HandleAsync(MessageEnvelope envelope, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref invocationCounter[0]);
            throw new InvalidOperationException("Simulated handler failure");
        }
    }
}
