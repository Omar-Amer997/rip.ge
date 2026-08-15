using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using rip.ge.Messaging.Configuration;

namespace rip.ge.Messaging.Connection;

public sealed class MessageQueueConnection(IOptions<MessageQueueConfigurations> options) : IAsyncDisposable
{
    private readonly object _sync = new();
    private readonly MessageQueueConfigurations _config = options.Value;
    private IConnection? _connection;
    private Task<IConnection>? _connectionTask;

    public Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            return _connectionTask ??= CreateConnectionAsync(cancellationToken);
        }
    }

    public async Task<IChannel> CreateChannelAsync(CancellationToken cancellationToken = default)
    {
        var connection = await GetConnectionAsync(cancellationToken);
        return await connection.CreateChannelAsync(cancellationToken: cancellationToken);
    }

    private async Task<IConnection> CreateConnectionAsync(CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = _config.Host,
            Port = _config.Port,
            VirtualHost = _config.VirtualHost,
            UserName = _config.UserName,
            Password = _config.Password,
            RequestedConnectionTimeout = TimeSpan.FromSeconds(_config.ConnectionTimeoutSeconds),
            RequestedHeartbeat = TimeSpan.FromSeconds(_config.RequestedHeartbeatSeconds),
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
        };

        var connection = await factory.CreateConnectionAsync(cancellationToken);
        _connection = connection;
        return connection;
    }

    public async ValueTask DisposeAsync()
    {
        IConnection? connection;
        lock (_sync)
        {
            connection = _connection;
            _connection = null;
            _connectionTask = null;
        }

        if (connection is not null)
            await connection.DisposeAsync();
    }
}
