using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using rip.ge.Infrastructure.Messaging.Services;
using rip.ge.Messaging.Contracts.Configuration;
using rip.ge.Messaging.Contracts.Messages;
using rip.ge.Messaging.Contracts.Topology;
using rip.ge.Messaging.Worker.Consumers;
using rip.ge.Messaging.Worker.HealthChecks;
using rip.ge.Messaging.Worker.Messaging;
using Testcontainers.RabbitMq;

namespace rip.ge.Messaging.Worker.Tests.Integration;

public sealed class UserRegisteredConsumerIntegrationTests : IAsyncLifetime
{
    private readonly RabbitMqContainer _rabbitMq = new RabbitMqBuilder()
        .WithImage("rabbitmq:3-management")
        .WithUsername("guest")
        .WithPassword("guest")
        .Build();

    private WebApplication? _workerApp;
    private int _retryQueueTtlSeconds = 30;
    private int _maxRetries = 3;

    public async Task InitializeAsync() => await _rabbitMq.StartAsync();

    public async Task DisposeAsync()
    {
        if (_workerApp is not null)
            await _workerApp.DisposeAsync();
        await _rabbitMq.DisposeAsync();
    }

    [Fact]
    public async Task ConsumeAsync_ProcessesMessageExactlyOnce()
    {
        var handler = new RecordingHandler();
        await StartWorkerAsync(handler);

        var message = CreateMessage();
        await PublishAsync(message);

        await WaitUntilAsync(() => handler.Count == 1, TimeSpan.FromSeconds(15));

        Assert.Equal(1, handler.Count);
        Assert.Equal(message, Assert.Single(handler.Handled));
    }

    [Fact]
    public async Task ConsumeAsync_DuplicateMessageId_IsSkipped()
    {
        var handler = new RecordingHandler();
        await StartWorkerAsync(handler);

        var message = CreateMessage();
        await PublishAsync(message);
        await WaitUntilAsync(() => handler.Count == 1, TimeSpan.FromSeconds(15));

        await PublishAsync(message);

        await Task.Delay(TimeSpan.FromSeconds(3));

        Assert.Equal(1, handler.Count);
    }

    [Fact]
    public async Task ConsumeAsync_MalformedPayload_IsParkedOnDeadLetterQueue()
    {
        var handler = new RecordingHandler();
        await StartWorkerAsync(handler);

        await PublishRawAsync(Encoding.UTF8.GetBytes("this is not valid json"));

        var dlqMessage = await GetSingleAsync(MessagingTopology.DeadLetterQueueName, TimeSpan.FromSeconds(15));

        Assert.NotNull(dlqMessage);
        Assert.Equal(0, handler.Count);
    }

    [Fact]
    public async Task ConsumeAsync_TransientFailures_RetryThenParkOnDeadLetterQueue()
    {
        var handler = new RecordingHandler { ThrowAlways = true };
        await StartWorkerAsync(handler, retryQueueTtlSeconds: 1, maxRetries: 3);

        var message = CreateMessage();
        await PublishAsync(message);

        var dlqMessage = await GetSingleAsync(MessagingTopology.DeadLetterQueueName, TimeSpan.FromSeconds(30));

        Assert.NotNull(dlqMessage);
        Assert.Equal(0, handler.Count);
    }

    private async Task StartWorkerAsync(RecordingHandler handler, int retryQueueTtlSeconds = 30, int maxRetries = 3)
    {
        _retryQueueTtlSeconds = retryQueueTtlSeconds;
        _maxRetries = maxRetries;

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["Messaging:Host"] = _rabbitMq.Hostname;
        builder.Configuration["Messaging:Port"] = _rabbitMq.GetMappedPublicPort(5672).ToString();
        builder.Configuration["Messaging:Username"] = "guest";
        builder.Configuration["Messaging:Password"] = "guest";
        builder.Configuration["Messaging:VirtualHost"] = "/";
        builder.Configuration["Messaging:RetryQueueTtlSeconds"] = _retryQueueTtlSeconds.ToString();
        builder.Configuration["Messaging:MaxRetries"] = _maxRetries.ToString();

        builder.Services.Configure<MessagingConfigurations>(builder.Configuration.GetSection("Messaging"));
        builder.Services.AddSingleton<RabbitMqChannelProvider>();
        builder.Services.AddSingleton<MessagingTopologyInitializer>();
        builder.Services.AddSingleton<IIdempotencyStore>(new InMemoryIdempotencyStore());
        builder.Services.AddScoped<IUserRegisteredMessageHandler>(_ => handler);
        builder.Services.AddSingleton<UserRegisteredMessageConsumer>();
        builder.Services.AddHostedService(services => services.GetRequiredService<UserRegisteredMessageConsumer>());
        builder.Services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq");

        _workerApp = builder.Build();
        _workerApp.MapHealthChecks("/health");
        await _workerApp.StartAsync();

        await WaitForHealthyAsync();
        await PurgeQueuesAsync();
    }

    private async Task PublishAsync(UserRegisteredMessage message)
    {
        using var broker = await ConnectAsync();
        var channel = broker.Channel;

        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        var properties = new BasicProperties
        {
            MessageId = message.MessageId.ToString(),
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
        };

        await channel.BasicPublishAsync(
            exchange: MessagingTopology.ExchangeName,
            routingKey: MessagingTopology.RoutingKey,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: CancellationToken.None);
    }

    private async Task PublishRawAsync(byte[] body)
    {
        using var broker = await ConnectAsync();
        var channel = broker.Channel;

        await channel.BasicPublishAsync(
            exchange: MessagingTopology.ExchangeName,
            routingKey: MessagingTopology.RoutingKey,
            mandatory: false,
            body: body,
            cancellationToken: CancellationToken.None);
    }

    private async Task<BrokerConnection> ConnectAsync()
    {
        var connection = await CreateConnectionFactory().CreateConnectionAsync("test-client");
        var channel = await connection.CreateChannelAsync();

        var configurations = CreateConfigurations();
        await new MessagingTopologyInitializer(Options.Create(configurations)).InitializeAsync(channel);

        return new BrokerConnection(connection, channel);
    }

    private async Task PurgeQueuesAsync()
    {
        using var broker = await ConnectAsync();
        var channel = broker.Channel;

        await channel.QueuePurgeAsync(MessagingTopology.MainQueueName);
        await channel.QueuePurgeAsync(MessagingTopology.RetryQueueName);
        await channel.QueuePurgeAsync(MessagingTopology.DeadLetterQueueName);
    }

    private ConnectionFactory CreateConnectionFactory() => new()
    {
        HostName = _rabbitMq.Hostname,
        Port = _rabbitMq.GetMappedPublicPort(5672),
        UserName = "guest",
        Password = "guest",
        VirtualHost = "/",
        AutomaticRecoveryEnabled = false,
    };

    private MessagingConfigurations CreateConfigurations() => new()
    {
        Host = _rabbitMq.Hostname,
        Port = _rabbitMq.GetMappedPublicPort(5672),
        Username = "guest",
        Password = "guest",
        VirtualHost = "/",
        RetryQueueTtlSeconds = _retryQueueTtlSeconds,
        MaxRetries = _maxRetries,
    };

    private async Task<byte[]?> GetSingleAsync(string queue, TimeSpan timeout)
    {
        using var broker = await ConnectAsync();
        var channel = broker.Channel;

        var deadline = DateTimeOffset.UtcNow.AddSeconds(timeout.TotalSeconds);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var result = await channel.BasicGetAsync(queue, autoAck: true, cancellationToken: CancellationToken.None);
            if (result is not null)
                return result.Body.ToArray();

            await Task.Delay(200);
        }

        return null;
    }

    private async Task WaitForHealthyAsync()
    {
        var baseUrl = _workerApp!.Urls.Single();
        using var client = new HttpClient();

        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                var response = await client.GetAsync($"{baseUrl}/health");
                if (response.IsSuccessStatusCode)
                    return;
            }
            catch
            {
                // Worker not ready yet.
            }

            await Task.Delay(250);
        }

        throw new TimeoutException("Worker did not become healthy in time.");
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(timeout.TotalSeconds);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (condition())
                return;

            await Task.Delay(200);
        }

        throw new TimeoutException("Condition was not met within the timeout.");
    }

    private static UserRegisteredMessage CreateMessage() => new(
        MessageId: Guid.NewGuid(),
        UserId: Guid.NewGuid(),
        Email: "newuser@rip.ge",
        UserName: "newuser",
        Name: "New User",
        OccurredAtUtc: DateTime.UtcNow);

    private sealed class BrokerConnection(IConnection connection, IChannel channel) : IDisposable
    {
        public IChannel Channel => channel;

        public void Dispose()
        {
            channel.Dispose();
            connection.Dispose();
        }
    }

    private sealed class RecordingHandler : IUserRegisteredMessageHandler
    {
        private readonly object _gate = new();
        private readonly List<UserRegisteredMessage> _handled = [];

        public bool ThrowAlways { get; set; }

        public int Count
        {
            get
            {
                lock (_gate)
                    return _handled.Count;
            }
        }

        public List<UserRegisteredMessage> Handled
        {
            get
            {
                lock (_gate)
                    return [.. _handled];
            }
        }

        public Task HandleAsync(UserRegisteredMessage message, CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                if (ThrowAlways)
                    throw new InvalidOperationException("Simulated transient handler failure.");

                _handled.Add(message);
            }

            return Task.CompletedTask;
        }
    }
}
