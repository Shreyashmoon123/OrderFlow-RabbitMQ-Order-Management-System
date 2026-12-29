using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OrderFlow.Application.DTOs.Messaging;
using OrderFlow.Application.Interfaces.Messaging;
using OrderFlow.Infrastructure.Messaging.Configurations;
using RabbitMQ.Client;

namespace OrderFlow.Infrastructure.Messaging.Publishers;

public class RabbitMqMessagePublisher : IMessagePublisher, IAsyncDisposable
{
    private readonly RabbitMqSettings _settings;
    private readonly ILogger<RabbitMqMessagePublisher> _logger;

    private IConnection? _connection;
    private IChannel? _channel;
    private bool _disposed;

    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private readonly SemaphoreSlim _publishLock = new(1, 1);

    public RabbitMqMessagePublisher(
        RabbitMqSettings settings,
        ILogger<RabbitMqMessagePublisher> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    private async Task<IConnection> GetConnectionAsync(
        CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true })
            return _connection;

        await _connectionLock.WaitAsync(cancellationToken);

        try
        {
            if (_connection is { IsOpen: true })
                return _connection;

            await DisposeChannelAsync();

            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }

            var factory = new ConnectionFactory
            {
                HostName = _settings.HostName,
                Port = _settings.Port,
                UserName = _settings.UserName,
                Password = _settings.Password,
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true,
                NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
            };

            _connection = await factory.CreateConnectionAsync(
                "OrderFlow-API",
                cancellationToken);

            _connection.ConnectionShutdownAsync += (_, args) =>
            {
                _logger.LogWarning(
                    "RabbitMQ publisher connection shut down. ReplyCode: {ReplyCode}, Reason: {ReplyText}",
                    args.ReplyCode,
                    args.ReplyText);
                return Task.CompletedTask;
            };

            _connection.RecoverySucceededAsync += (_, _) =>
            {
                _logger.LogInformation("RabbitMQ publisher connection recovered.");
                return Task.CompletedTask;
            };

            return _connection;
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    private async Task<IChannel> GetChannelAsync(
        CancellationToken cancellationToken)
    {
        var connection = await GetConnectionAsync(cancellationToken);

        if (_channel is { IsOpen: true })
            return _channel;

        await DisposeChannelAsync();

        var channelOptions = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);

        _channel = await connection.CreateChannelAsync(
            channelOptions,
            cancellationToken);

        _channel.BasicReturnAsync += (_, args) =>
        {
            _logger.LogError(
                "RabbitMQ message was returned unrouted. Exchange: {Exchange}, RoutingKey: {RoutingKey}, ReplyCode: {ReplyCode}, Reason: {ReplyText}",
                args.Exchange,
                args.RoutingKey,
                args.ReplyCode,
                args.ReplyText);
            return Task.CompletedTask;
        };

        await RabbitMqTopology.DeclareOrderTopologyAsync(
            _channel,
            _settings,
            cancellationToken);

        return _channel;
    }

    public async Task PublishOrderCreatedAsync(
        OrderCreatedMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _publishLock.WaitAsync(cancellationToken);

        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            var channel = await GetChannelAsync(cancellationToken);

            var messageBody = JsonSerializer.Serialize(message);
            var body = Encoding.UTF8.GetBytes(messageBody);

            var properties = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                MessageId = message.OrderId.ToString(),
                CorrelationId = message.OrderId.ToString(),
                Type = nameof(OrderCreatedMessage),
                Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            };

            await channel.BasicPublishAsync(
                exchange: _settings.ExchangeName,
                routingKey: _settings.RoutingKey,
                mandatory: true,
                basicProperties: properties,
                body: body,
                cancellationToken: cancellationToken);

            _logger.LogInformation(
                "Order created message published. OrderId: {OrderId}, OrderNumber: {OrderNumber}, Exchange: {Exchange}, RoutingKey: {RoutingKey}",
                message.OrderId,
                message.OrderNumber,
                _settings.ExchangeName,
                _settings.RoutingKey);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Failed to publish order created message. OrderId: {OrderId}, OrderNumber: {OrderNumber}",
                message.OrderId,
                message.OrderNumber);

            // Discard channel so the next publish establishes a clean channel and topology.
            await DisposeChannelAsync();

            throw;
        }
        finally
        {
            _publishLock.Release();
        }
    }

    private async Task DisposeChannelAsync()
    {
        if (_channel is null)
            return;

        try
        {
            await _channel.DisposeAsync();
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Error while disposing RabbitMQ publisher channel.");
        }
        finally
        {
            _channel = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;

        await _publishLock.WaitAsync();
        try
        {
            await DisposeChannelAsync();

            if (_connection is not null)
            {
                try
                {
                    await _connection.DisposeAsync();
                }
                catch (Exception exception)
                {
                    _logger.LogDebug(exception, "Error while disposing RabbitMQ publisher connection.");
                }
                finally
                {
                    _connection = null;
                }
            }
        }
        finally
        {
            _publishLock.Release();
        }

        _connectionLock.Dispose();
        _publishLock.Dispose();
    }
}