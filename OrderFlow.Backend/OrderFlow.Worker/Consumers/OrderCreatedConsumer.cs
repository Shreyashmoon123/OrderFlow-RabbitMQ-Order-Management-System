using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrderFlow.Application.DTOs.Messaging;
using OrderFlow.Application.Interfaces.Repositories;
using OrderFlow.Domain.Enums;
using OrderFlow.Infrastructure.Messaging;
using OrderFlow.Infrastructure.Messaging.Configurations;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace OrderFlow.Worker.Consumers;

public enum OrderProcessingResult
{
    Completed,
    SkippedAlreadyProcessed,
    SkippedTerminalStatus,
    NotFound
}

public class OrderCreatedConsumer
{
    private const int MaxPayloadPreviewLength = 200;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RabbitMqSettings _settings;
    private readonly ILogger<OrderCreatedConsumer> _logger;

    public TimeSpan ProcessingDelay { get; init; } = TimeSpan.FromSeconds(2);

    public OrderCreatedConsumer(
        IServiceScopeFactory scopeFactory,
        RabbitMqSettings settings,
        ILogger<OrderCreatedConsumer> logger)
    {
        _scopeFactory = scopeFactory;
        _settings = settings;
        _logger = logger;
    }

    public async Task HandleMessageAsync(
        BasicDeliverEventArgs eventArgs,
        IChannel channel,
        CancellationToken cancellationToken)
    {
        var message = TryDeserializeMessage(eventArgs.Body, out var validationError);

        if (message == null)
        {
            var payloadPreview = GetTruncatedPayloadPreview(eventArgs.Body);
            _logger.LogWarning(
                "Invalid order message received. DeliveryTag: {DeliveryTag}, Reason: {Reason}, PayloadPreview: {PayloadPreview}",
                eventArgs.DeliveryTag,
                validationError,
                payloadPreview);

            await DeadLetterOrNackAsync(
                eventArgs,
                channel,
                reason: validationError ?? "Invalid message payload.",
                retryCount: RabbitMqTopology.GetRetryCount(eventArgs.BasicProperties));

            return;
        }

        try
        {
            await ProcessOrderAsync(message.OrderId, cancellationToken);

            await channel.BasicAckAsync(
                eventArgs.DeliveryTag,
                multiple: false,
                cancellationToken: cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Worker is shutting down. Leaving the message unacknowledged lets
            // RabbitMQ requeue it when the channel closes.
            _logger.LogInformation(
                "Processing cancelled during shutdown for OrderId: {OrderId}, DeliveryTag: {DeliveryTag}.",
                message.OrderId,
                eventArgs.DeliveryTag);
        }
        catch (Exception exception)
        {
            await HandleProcessingFailureAsync(
                message.OrderId,
                eventArgs,
                channel,
                exception);
        }
    }

    public OrderCreatedMessage? TryDeserializeMessage(
        ReadOnlyMemory<byte> body,
        out string? errorReason)
    {
        if (body.IsEmpty)
        {
            errorReason = "Message body is empty.";
            return null;
        }

        string messageBody;
        try
        {
            messageBody = Encoding.UTF8.GetString(body.Span);
        }
        catch (Exception)
        {
            errorReason = "Message body is not valid UTF-8.";
            return null;
        }

        if (string.IsNullOrWhiteSpace(messageBody))
        {
            errorReason = "Message body is blank.";
            return null;
        }

        OrderCreatedMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<OrderCreatedMessage>(
                messageBody,
                SerializerOptions);
        }
        catch (JsonException)
        {
            errorReason = "Message body is not valid JSON.";
            return null;
        }

        if (message == null)
        {
            errorReason = "Deserialized message was null.";
            return null;
        }

        if (message.OrderId == Guid.Empty)
        {
            errorReason = "OrderId is missing or empty.";
            return null;
        }

        errorReason = null;
        return message;
    }

    public async Task<OrderProcessingResult> ProcessOrderAsync(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var orderRepository =
            scope.ServiceProvider.GetRequiredService<IOrderRepository>();

        var order = await orderRepository.GetByIdAsync(orderId, cancellationToken);

        if (order == null)
        {
            _logger.LogWarning(
                "Order {OrderId} not found in database. Acknowledging message.",
                orderId);

            return OrderProcessingResult.NotFound;
        }

        if (order.Status == OrderStatus.Completed)
        {
            _logger.LogInformation(
                "Duplicate message ignored. Order {OrderNumber} ({OrderId}) is already Completed.",
                order.OrderNumber,
                order.Id);

            return OrderProcessingResult.SkippedAlreadyProcessed;
        }

        if (order.Status is OrderStatus.Cancelled or OrderStatus.Failed)
        {
            _logger.LogWarning(
                "Skipping order message. Order {OrderNumber} ({OrderId}) is in terminal status {Status}.",
                order.OrderNumber,
                order.Id,
                order.Status);

            return OrderProcessingResult.SkippedTerminalStatus;
        }

        if (order.Status == OrderStatus.Pending)
        {
            order.Status = OrderStatus.Processing;
            order.UpdatedAt = DateTime.UtcNow;

            await orderRepository.UpdateAsync(order, cancellationToken);

            _logger.LogInformation(
                "Order {OrderNumber} ({OrderId}) transitioned to Processing.",
                order.OrderNumber,
                order.Id);
        }
        else
        {
            _logger.LogInformation(
                "Resuming processing for Order {OrderNumber} ({OrderId}) currently in status {Status}.",
                order.OrderNumber,
                order.Id,
                order.Status);
        }

        if (ProcessingDelay > TimeSpan.Zero)
        {
            await Task.Delay(ProcessingDelay, cancellationToken);
        }

        order.Status = OrderStatus.Completed;
        order.UpdatedAt = DateTime.UtcNow;

        await orderRepository.UpdateAsync(order, cancellationToken);

        _logger.LogInformation(
            "Order {OrderNumber} ({OrderId}) completed successfully.",
            order.OrderNumber,
            order.Id);

        return OrderProcessingResult.Completed;
    }

    private async Task HandleProcessingFailureAsync(
        Guid orderId,
        BasicDeliverEventArgs eventArgs,
        IChannel channel,
        Exception exception)
    {
        var currentRetryCount = RabbitMqTopology.GetRetryCount(eventArgs.BasicProperties);

        if (currentRetryCount < _settings.MaxRetryCount)
        {
            var nextRetryCount = currentRetryCount + 1;

            _logger.LogWarning(
                exception,
                "Failed to process Order {OrderId}. Scheduling retry {Attempt}/{MaxRetries} after {DelayMs}ms. DeliveryTag: {DeliveryTag}",
                orderId,
                nextRetryCount,
                _settings.MaxRetryCount,
                _settings.RetryDelayMilliseconds,
                eventArgs.DeliveryTag);

            try
            {
                var properties = ClonePropertiesWithHeaders(
                    eventArgs.BasicProperties,
                    new Dictionary<string, object?>
                    {
                        [RabbitMqTopology.RetryCountHeader] = nextRetryCount,
                        [RabbitMqTopology.FailureReasonHeader] = exception.GetType().Name,
                        [RabbitMqTopology.OriginalQueueHeader] = _settings.QueueName
                    });

                await channel.BasicPublishAsync(
                    exchange: _settings.RetryExchangeName,
                    routingKey: _settings.RetryRoutingKey,
                    mandatory: true,
                    basicProperties: properties,
                    body: eventArgs.Body,
                    cancellationToken: CancellationToken.None);

                await channel.BasicAckAsync(
                    eventArgs.DeliveryTag,
                    multiple: false,
                    cancellationToken: CancellationToken.None);

                return;
            }
            catch (Exception retryException)
            {
                _logger.LogError(
                    retryException,
                    "Failed to publish Order {OrderId} to retry queue. Rejecting without requeue to dead-letter queue.",
                    orderId);

                await SafeNackWithoutRequeueAsync(channel, eventArgs.DeliveryTag);
                return;
            }
        }

        _logger.LogError(
            exception,
            "Order {OrderId} exhausted max retries ({MaxRetries}). Moving message to DLQ {DlqName}.",
            orderId,
            _settings.MaxRetryCount,
            _settings.DeadLetterQueueName);

        await TryMarkOrderFailedAsync(orderId);

        await DeadLetterOrNackAsync(
            eventArgs,
            channel,
            reason: $"Max retries ({_settings.MaxRetryCount}) exceeded: {exception.GetType().Name}",
            retryCount: currentRetryCount);
    }

    private async Task DeadLetterOrNackAsync(
        BasicDeliverEventArgs eventArgs,
        IChannel channel,
        string reason,
        int retryCount)
    {
        try
        {
            var properties = ClonePropertiesWithHeaders(
                eventArgs.BasicProperties,
                new Dictionary<string, object?>
                {
                    [RabbitMqTopology.RetryCountHeader] = retryCount,
                    [RabbitMqTopology.FailureReasonHeader] = reason,
                    [RabbitMqTopology.OriginalQueueHeader] = _settings.QueueName,
                    [RabbitMqTopology.FailedAtUtcHeader] = DateTime.UtcNow.ToString("O")
                });

            await channel.BasicPublishAsync(
                exchange: _settings.DeadLetterExchangeName,
                routingKey: _settings.DeadLetterRoutingKey,
                mandatory: true,
                basicProperties: properties,
                body: eventArgs.Body,
                cancellationToken: CancellationToken.None);

            await channel.BasicAckAsync(
                eventArgs.DeliveryTag,
                multiple: false,
                cancellationToken: CancellationToken.None);
        }
        catch (Exception dlqException)
        {
            _logger.LogError(
                dlqException,
                "Failed to publish message to DLQ {DlqName}. Rejecting without requeue. DeliveryTag: {DeliveryTag}",
                _settings.DeadLetterQueueName,
                eventArgs.DeliveryTag);

            await SafeNackWithoutRequeueAsync(channel, eventArgs.DeliveryTag);
        }
    }

    private async Task SafeNackWithoutRequeueAsync(IChannel channel, ulong deliveryTag)
    {
        try
        {
            await channel.BasicNackAsync(
                deliveryTag,
                multiple: false,
                requeue: false,
                cancellationToken: CancellationToken.None);
        }
        catch (Exception nackException)
        {
            _logger.LogError(
                nackException,
                "Unable to reject RabbitMQ message. DeliveryTag: {DeliveryTag}",
                deliveryTag);
        }
    }

    private async Task TryMarkOrderFailedAsync(Guid orderId)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var orderRepository =
                scope.ServiceProvider.GetRequiredService<IOrderRepository>();

            var order = await orderRepository.GetByIdAsync(orderId, CancellationToken.None);
            if (order == null || order.Status is OrderStatus.Completed or OrderStatus.Cancelled)
                return;

            order.Status = OrderStatus.Failed;
            order.UpdatedAt = DateTime.UtcNow;

            await orderRepository.UpdateAsync(order, CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Unable to mark Order {OrderId} as Failed before moving message to DLQ.",
                orderId);
        }
    }

    private static BasicProperties ClonePropertiesWithHeaders(
        IReadOnlyBasicProperties? source,
        IDictionary<string, object?> overrides)
    {
        var headers = new Dictionary<string, object?>();

        if (source?.Headers != null)
        {
            foreach (var kvp in source.Headers)
            {
                headers[kvp.Key] = kvp.Value;
            }
        }

        foreach (var kvp in overrides)
        {
            headers[kvp.Key] = kvp.Value;
        }

        return new BasicProperties
        {
            Persistent = true,
            ContentType = source?.ContentType ?? "application/json",
            MessageId = source?.MessageId,
            CorrelationId = source?.CorrelationId,
            Type = source?.Type,
            Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
            Headers = headers
        };
    }

    private static string GetTruncatedPayloadPreview(ReadOnlyMemory<byte> body)
    {
        if (body.IsEmpty)
            return "<empty>";

        try
        {
            var text = Encoding.UTF8.GetString(body.Span);
            return text.Length <= MaxPayloadPreviewLength
                ? text
                : text[..MaxPayloadPreviewLength] + "...";
        }
        catch
        {
            return $"<binary:{body.Length} bytes>";
        }
    }
}
