namespace OrderFlow.Infrastructure.Messaging.Configurations;

public class RabbitMqSettings
{
    public string HostName { get; set; } = "localhost";

    public int Port { get; set; } = 5672;

    public string UserName { get; set; } = "guest";

    public string Password { get; set; } = "guest";

    public string ExchangeName { get; set; } = "orderflow.exchange";

    public string QueueName { get; set; } = "order.created.queue";

    public string RoutingKey { get; set; } = "order.created";

    public string DeadLetterExchangeName { get; set; } = "orderflow.dlx";

    public string DeadLetterQueueName { get; set; } = "order.created.dlq";

    public string DeadLetterRoutingKey { get; set; } = "order.created.dlq";

    public string RetryExchangeName { get; set; } = "orderflow.retry.exchange";

    public string RetryQueueName { get; set; } = "order.created.retry.queue";

    public string RetryRoutingKey { get; set; } = "order.created.retry";

    public int MaxRetryCount { get; set; } = 3;

    public int RetryDelayMilliseconds { get; set; } = 5000;
}