using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderFlow.Application.Interfaces.Messaging;
using OrderFlow.Application.Interfaces.Repositories;
using OrderFlow.Infrastructure.Messaging.Configurations;
using OrderFlow.Infrastructure.Messaging.Publishers;
using OrderFlow.Infrastructure.Persistence;
using OrderFlow.Infrastructure.Persistence.Repositories;

namespace OrderFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString =
            configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Database connection string 'DefaultConnection' is missing.");
        }

        services.AddDbContext<ApplicationDbContext>(options =>
        {
            options.UseSqlServer(connectionString);
        });

        var rabbitMqSection = configuration.GetSection("RabbitMQ");

        var rabbitMqSettings = new RabbitMqSettings
        {
            HostName = rabbitMqSection["HostName"] ?? "localhost",

            Port = int.TryParse(rabbitMqSection["Port"], out var port) && port > 0
                ? port
                : 5672,

            UserName = rabbitMqSection["UserName"] ?? "guest",

            Password = rabbitMqSection["Password"] ?? "guest",

            ExchangeName = rabbitMqSection["ExchangeName"]
                ?? "orderflow.exchange",

            QueueName = rabbitMqSection["QueueName"]
                ?? "order.created.queue",

            RoutingKey = rabbitMqSection["RoutingKey"]
                ?? "order.created",

            DeadLetterExchangeName = rabbitMqSection["DeadLetterExchangeName"]
                ?? "orderflow.dlx",

            DeadLetterQueueName = rabbitMqSection["DeadLetterQueueName"]
                ?? "order.created.dlq",

            DeadLetterRoutingKey = rabbitMqSection["DeadLetterRoutingKey"]
                ?? "order.created.dlq",

            RetryExchangeName = rabbitMqSection["RetryExchangeName"]
                ?? "orderflow.retry.exchange",

            RetryQueueName = rabbitMqSection["RetryQueueName"]
                ?? "order.created.retry.queue",

            RetryRoutingKey = rabbitMqSection["RetryRoutingKey"]
                ?? "order.created.retry",

            MaxRetryCount = int.TryParse(rabbitMqSection["MaxRetryCount"], out var maxRetry) && maxRetry >= 0
                ? maxRetry
                : 3,

            RetryDelayMilliseconds = int.TryParse(rabbitMqSection["RetryDelayMilliseconds"], out var retryDelay) && retryDelay > 0
                ? retryDelay
                : 5000
        };

        services.AddSingleton(rabbitMqSettings);

        services.AddScoped<IOrderRepository, OrderRepository>();

        services.AddSingleton<IMessagePublisher, RabbitMqMessagePublisher>();

        return services;
    }
}