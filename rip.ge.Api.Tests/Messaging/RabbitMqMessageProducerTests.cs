using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using rip.ge.Infrastructure.Messaging.Services;
using rip.ge.Messaging.Contracts.Configuration;
using rip.ge.Messaging.Contracts.Messages;
using rip.ge.Messaging.Contracts.Topology;
using Testcontainers.RabbitMq;

namespace rip.ge.Api.Tests.Messaging;

public sealed class RabbitMqMessageProducerTests : IAsyncLifetime
{
    private readonly RabbitMqContainer _rabbitMq = new RabbitMqBuilder()
        .WithImage("rabbitmq:3-management")
        .WithUsername("guest")
        .WithPassword("guest")
        .Build();

    public async Task InitializeAsync() => await _rabbitMq.StartAsync();

    public async Task DisposeAsync() => await _rabbitMq.DisposeAsync();

    [Fact]
    public async Task PublishAsync_DeliversDeserializableMessageOnMainQueue()
    {
        var configurations = CreateConfigurations();
        using var provider = new RabbitMqChannelProvider(
            Options.Create(configurations),
            NullLogger<RabbitMqChannelProvider>.Instance);

        var publisher = new RabbitMqUserRegisteredMessagePublisher(
            provider,
            NullLogger<RabbitMqUserRegisteredMessagePublisher>.Instance);

        var channel = await provider.GetChannelAsync();
        await DeclareProducerTopologyAsync(channel);
        await channel.QueuePurgeAsync(MessagingTopology.MainQueueName, CancellationToken.None);

        var expected = new UserRegisteredMessage(
            MessageId: Guid.NewGuid(),
            UserId: Guid.NewGuid(),
            Email: "newuser@rip.ge",
            UserName: "newuser",
            Name: "New User",
            OccurredAtUtc: DateTime.UtcNow);

        await publisher.PublishAsync(expected);

        var received = await ConsumeSingleAsync(channel);

        Assert.Equal(expected.MessageId, received.MessageId);
        Assert.Equal(expected.UserId, received.UserId);
        Assert.Equal(expected.Email, received.Email);
        Assert.Equal(expected.UserName, received.UserName);
        Assert.Equal(expected.Name, received.Name);
        Assert.Equal(expected.OccurredAtUtc, received.OccurredAtUtc);
    }

    private MessagingConfigurations CreateConfigurations() => new()
    {
        Host = _rabbitMq.Hostname,
        Port = _rabbitMq.GetMappedPublicPort(5672),
        Username = "guest",
        Password = "guest",
        VirtualHost = "/",
    };

    private static async Task DeclareProducerTopologyAsync(IChannel channel)
    {
        await channel.ExchangeDeclareAsync(
            exchange: MessagingTopology.ExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            arguments: null,
            passive: false,
            noWait: false,
            cancellationToken: CancellationToken.None);

        await channel.QueueDeclareAsync(
            queue: MessagingTopology.MainQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            passive: false,
            noWait: false,
            cancellationToken: CancellationToken.None);

        await channel.QueueBindAsync(
            queue: MessagingTopology.MainQueueName,
            exchange: MessagingTopology.ExchangeName,
            routingKey: MessagingTopology.RoutingKey,
            arguments: null,
            noWait: false,
            cancellationToken: CancellationToken.None);
    }

    private static async Task<UserRegisteredMessage> ConsumeSingleAsync(IChannel channel)
    {
        var tcs = new TaskCompletionSource<UserRegisteredMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) =>
        {
            var message = System.Text.Json.JsonSerializer.Deserialize<UserRegisteredMessage>(delivery.Body.Span);
            tcs.TrySetResult(message!);
            return Task.CompletedTask;
        };

        await channel.BasicConsumeAsync(
            queue: MessagingTopology.MainQueueName,
            autoAck: true,
            consumerTag: string.Empty,
            noLocal: false,
            exclusive: false,
            arguments: null,
            consumer: consumer,
            cancellationToken: CancellationToken.None);

        return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(15));
    }
}
