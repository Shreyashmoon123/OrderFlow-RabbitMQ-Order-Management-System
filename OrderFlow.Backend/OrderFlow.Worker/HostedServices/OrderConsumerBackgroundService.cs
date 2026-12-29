using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrderFlow.Infrastructure.Messaging;
using OrderFlow.Infrastructure.Messaging.Configurations;
using OrderFlow.Worker.Consumers;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace OrderFlow.Worker.HostedServices;

public class OrderConsumerBackgroundService : BackgroundService
{
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    private readonly RabbitMqSettings _settings;
    private readonly OrderCreatedConsumer _consumer;
    private readonly ILogger<OrderConsumerBackgroundService> _logger;

    public OrderConsumerBackgroundService(
        RabbitMqSettings settings,
        OrderCreatedConsumer consumer,
        ILogger<OrderConsumerBackgroundService> logger)
    {
        _settings = settings;
        _consumer = consumer;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            IConnection? connection = null;
            IChannel? channel = null;
            string? consumerTag = null;

            try
            {
                var factory = new ConnectionFactory
                {
                    HostName = _settings.HostName,
                    Port = _settings.Port,
                    UserName = _settings.UserName,
                    Password = _settings.Password,
                    AutomaticRecoveryEnabled = true,
                    TopologyRecoveryEnabled = true,
                    NetworkRecoveryInterval = ReconnectDelay
                };

                connection = await factory.CreateConnectionAsync(
                    "OrderFlow-Worker",
                    stoppingToken);

                connection.ConnectionShutdownAsync += (_, args) =>
                {
                    _logger.LogWarning(
                        "RabbitMQ worker connection shut down. ReplyCode: {ReplyCode}, Reason: {ReplyText}",
                        args.ReplyCode,
                        args.ReplyText);
                    return Task.CompletedTask;
                };

                connection.RecoverySucceededAsync += (_, _) =>
                {
                    _logger.LogInformation("RabbitMQ worker connection recovered.");
                    return Task.CompletedTask;
                };

                channel = await connection.CreateChannelAsync(
                    cancellationToken: stoppingToken);

                channel.ChannelShutdownAsync += (_, args) =>
                {
                    _logger.LogWarning(
                        "RabbitMQ worker channel shut down. ReplyCode: {ReplyCode}, Reason: {ReplyText}",
                        args.ReplyCode,
                        args.ReplyText);
                    return Task.CompletedTask;
                };

                await RabbitMqTopology.DeclareOrderTopologyAsync(
                    channel,
                    _settings,
                    stoppingToken);

                await channel.BasicQosAsync(
                    prefetchSize: 0,
                    prefetchCount: 1,
                    global: false,
                    cancellationToken: stoppingToken);

                var rabbitConsumer = new AsyncEventingBasicConsumer(channel);

                rabbitConsumer.ReceivedAsync += async (_, eventArgs) =>
                {
                    await _consumer.HandleMessageAsync(
                        eventArgs,
                        channel,
                        stoppingToken);
                };

                consumerTag = await channel.BasicConsumeAsync(
                    queue: _settings.QueueName,
                    autoAck: false,
                    consumer: rabbitConsumer,
                    cancellationToken: stoppingToken);

                _logger.LogInformation(
                    "OrderFlow Worker is listening to queue: {QueueName} (DLQ: {DlqName}, RetryQueue: {RetryQueueName}, MaxRetries: {MaxRetries})",
                    _settings.QueueName,
                    _settings.DeadLetterQueueName,
                    _settings.RetryQueueName,
                    _settings.MaxRetryCount);

                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                _logger.LogInformation("OrderFlow Worker is stopping gracefully.");
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "OrderFlow Worker lost connection or failed to start. Retrying in {DelaySeconds}s...",
                    ReconnectDelay.TotalSeconds);
            }
            finally
            {
                if (channel != null && !string.IsNullOrEmpty(consumerTag) && channel.IsOpen)
                {
                    try
                    {
                        await channel.BasicCancelAsync(consumerTag, cancellationToken: CancellationToken.None);
                    }
                    catch (Exception cancelException)
                    {
                        _logger.LogDebug(
                            cancelException,
                            "Error while cancelling RabbitMQ consumer {ConsumerTag} during shutdown.",
                            consumerTag);
                    }
                }

                if (channel != null)
                {
                    try
                    {
                        await channel.DisposeAsync();
                    }
                    catch (Exception disposeException)
                    {
                        _logger.LogDebug(disposeException, "Error while disposing RabbitMQ worker channel.");
                    }
                }

                if (connection != null)
                {
                    try
                    {
                        await connection.DisposeAsync();
                    }
                    catch (Exception disposeException)
                    {
                        _logger.LogDebug(disposeException, "Error while disposing RabbitMQ worker connection.");
                    }
                }
            }

            if (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(ReconnectDelay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }
}
