using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using rip.ge.Messaging.Contracts.Configuration;

namespace rip.ge.Infrastructure.Messaging.Services;

/// <summary>
/// Lazily-created, auto-recovering RabbitMQ connection + channel holder shared
/// by the producer (rip.ge.Api) and the consumer (rip.ge.Messaging.Worker).
/// </summary>
public sealed class RabbitMqChannelProvider(
    IOptions<MessagingConfigurations> configurations,
    ILogger<RabbitMqChannelProvider> logger) : IDisposable
{
    private readonly MessagingConfigurations _configurations = configurations.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private IConnection? _connection;
    private IChannel? _channel;

    public async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken = default)
    {
        if (_channel is { IsOpen: true })
            return _channel;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_channel is { IsOpen: true })
                return _channel;

            var factory = new ConnectionFactory
            {
                HostName = _configurations.Host,
                Port = _configurations.Port,
                UserName = _configurations.Username,
                Password = _configurations.Password,
                VirtualHost = _configurations.VirtualHost,
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true,
            };

            _connection = await factory.CreateConnectionAsync(clientProvidedName: "rip.ge", cancellationToken);
            _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);

            logger.LogInformation(
                "Connected to RabbitMQ at {Host}:{Port}/{VirtualHost}",
                _configurations.Host, _configurations.Port, _configurations.VirtualHost);
        }
        finally
        {
            _gate.Release();
        }

        return _channel!;
    }

    public void Dispose()
    {
        _channel?.Dispose();
        _connection?.Dispose();
        _gate.Dispose();
    }
}
