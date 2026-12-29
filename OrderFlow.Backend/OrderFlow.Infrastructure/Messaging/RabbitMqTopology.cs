using RabbitMQ.Client;
using OrderFlow.Infrastructure.Messaging.Configurations;

namespace OrderFlow.Infrastructure.Messaging;

public static class RabbitMqTopology
{
    public const string RetryCountHeader = "x-retry-count";
    public const string FailureReasonHeader = "x-failure-reason";
    public const string FailedAtUtcHeader = "x-failed-at-utc";
    public const string OriginalQueueHeader = "x-original-queue";

    public static async Task DeclareOrderTopologyAsync(
        IChannel channel,
        RabbitMqSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(settings);

        // 1. Exchanges (all durable direct)
        await channel.ExchangeDeclareAsync(
            exchange: settings.ExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            exchange: settings.DeadLetterExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            exchange: settings.RetryExchangeName,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        // 2. Dead-letter queue
        await channel.QueueDeclareAsync(
            queue: settings.DeadLetterQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            queue: settings.DeadLetterQueueName,
            exchange: settings.DeadLetterExchangeName,
            routingKey: settings.DeadLetterRoutingKey,
            cancellationToken: cancellationToken);

        // 3. Delayed retry queue (routes expired messages back to main exchange)
        var retryQueueArguments = new Dictionary<string, object?>
        {
            ["x-message-ttl"] = settings.RetryDelayMilliseconds,
            ["x-dead-letter-exchange"] = settings.ExchangeName,
            ["x-dead-letter-routing-key"] = settings.RoutingKey
        };

        await channel.QueueDeclareAsync(
            queue: settings.RetryQueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: retryQueueArguments,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            queue: settings.RetryQueueName,
            exchange: settings.RetryExchangeName,
            routingKey: settings.RetryRoutingKey,
            cancellationToken: cancellationToken);

        // 4. Main queue (dead-letters rejected messages to DLX)
        var mainQueueArguments = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = settings.DeadLetterExchangeName,
            ["x-dead-letter-routing-key"] = settings.DeadLetterRoutingKey
        };

        await channel.QueueDeclareAsync(
            queue: settings.QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: mainQueueArguments,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            queue: settings.QueueName,
            exchange: settings.ExchangeName,
            routingKey: settings.RoutingKey,
            cancellationToken: cancellationToken);
    }

    public static int GetRetryCount(IReadOnlyBasicProperties? properties)
    {
        if (properties?.Headers == null ||
            !properties.Headers.TryGetValue(RetryCountHeader, out var rawValue) ||
            rawValue == null)
        {
            return 0;
        }

        return rawValue switch
        {
            int i => Math.Max(0, i),
            long l => (int)Math.Clamp(l, 0, int.MaxValue),
            short s => Math.Max(0, (int)s),
            byte b => b,
            byte[] bytes when int.TryParse(
                System.Text.Encoding.UTF8.GetString(bytes), out var parsed) => Math.Max(0, parsed),
            string str when int.TryParse(str, out var parsed) => Math.Max(0, parsed),
            _ => 0
        };
    }
}
