using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using OrderFlow.Application.DTOs.Messaging;
using OrderFlow.Domain.Entities;
using OrderFlow.Domain.Enums;
using OrderFlow.Infrastructure.Messaging;
using OrderFlow.Infrastructure.Messaging.Configurations;
using OrderFlow.Tests.Fakes;
using OrderFlow.Worker.Consumers;
using RabbitMQ.Client;
using Xunit;

namespace OrderFlow.Tests;

public class OrderCreatedConsumerTests
{
    private static (OrderCreatedConsumer Consumer, FakeOrderRepository Repo) CreateSut()
    {
        var repo = new FakeOrderRepository();
        var scopeFactory = new FakeScopeFactory(repo);
        var settings = new RabbitMqSettings();
        var consumer = new OrderCreatedConsumer(
            scopeFactory,
            settings,
            NullLogger<OrderCreatedConsumer>.Instance)
        {
            ProcessingDelay = TimeSpan.Zero
        };

        return (consumer, repo);
    }

    [Fact]
    public async Task ProcessOrderAsync_PendingOrder_TransitionsToProcessingThenCompleted()
    {
        var (consumer, repo) = CreateSut();
        var order = new Order
        {
            Id = Guid.NewGuid(),
            OrderNumber = "ORD-20261229-ABC123",
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            TotalAmount = 100m,
            Status = OrderStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };
        repo.Seed(order);

        var result = await consumer.ProcessOrderAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderProcessingResult.Completed, result);
        Assert.Equal(OrderStatus.Completed, order.Status);
        Assert.NotNull(order.UpdatedAt);
        Assert.Equal(2, repo.UpdateCallCount);
        Assert.Equal([OrderStatus.Processing, OrderStatus.Completed], repo.ObservedStatusesOnUpdate);
    }

    [Fact]
    public async Task ProcessOrderAsync_DuplicateCompletedOrder_SkipsWithoutModifying()
    {
        var (consumer, repo) = CreateSut();
        var originalUpdatedAt = new DateTime(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc);
        var order = new Order
        {
            Id = Guid.NewGuid(),
            OrderNumber = "ORD-20261229-DUP001",
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            TotalAmount = 100m,
            Status = OrderStatus.Completed,
            CreatedAt = originalUpdatedAt.AddMinutes(-5),
            UpdatedAt = originalUpdatedAt
        };
        repo.Seed(order);

        var result = await consumer.ProcessOrderAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderProcessingResult.SkippedAlreadyProcessed, result);
        Assert.Equal(OrderStatus.Completed, order.Status);
        Assert.Equal(originalUpdatedAt, order.UpdatedAt);
        Assert.Equal(0, repo.UpdateCallCount);
    }

    [Theory]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Failed)]
    public async Task ProcessOrderAsync_TerminalStatusOrder_SkipsWithoutOverwriting(OrderStatus terminalStatus)
    {
        var (consumer, repo) = CreateSut();
        var order = new Order
        {
            Id = Guid.NewGuid(),
            OrderNumber = "ORD-20261229-TERM01",
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            TotalAmount = 100m,
            Status = terminalStatus,
            CreatedAt = DateTime.UtcNow
        };
        repo.Seed(order);

        var result = await consumer.ProcessOrderAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderProcessingResult.SkippedTerminalStatus, result);
        Assert.Equal(terminalStatus, order.Status);
        Assert.Equal(0, repo.UpdateCallCount);
    }

    [Fact]
    public async Task ProcessOrderAsync_ProcessingOrder_RecoversAndCompletes()
    {
        var (consumer, repo) = CreateSut();
        var order = new Order
        {
            Id = Guid.NewGuid(),
            OrderNumber = "ORD-20261229-REC001",
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            TotalAmount = 50m,
            Status = OrderStatus.Processing,
            CreatedAt = DateTime.UtcNow
        };
        repo.Seed(order);

        var result = await consumer.ProcessOrderAsync(order.Id, CancellationToken.None);

        Assert.Equal(OrderProcessingResult.Completed, result);
        Assert.Equal(OrderStatus.Completed, order.Status);
        Assert.Equal(1, repo.UpdateCallCount);
    }

    [Fact]
    public async Task ProcessOrderAsync_MissingOrder_ReturnsNotFound()
    {
        var (consumer, repo) = CreateSut();

        var result = await consumer.ProcessOrderAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(OrderProcessingResult.NotFound, result);
        Assert.Equal(0, repo.UpdateCallCount);
    }

    [Fact]
    public void TryDeserializeMessage_ValidMessage_ReturnsMessage()
    {
        var (consumer, _) = CreateSut();
        var expectedId = Guid.NewGuid();
        var json = JsonSerializer.Serialize(new OrderCreatedMessage
        {
            OrderId = expectedId,
            OrderNumber = "ORD-20261229-XYZ999"
        });

        var result = consumer.TryDeserializeMessage(Encoding.UTF8.GetBytes(json), out var error);

        Assert.NotNull(result);
        Assert.Null(error);
        Assert.Equal(expectedId, result.OrderId);
        Assert.Equal("ORD-20261229-XYZ999", result.OrderNumber);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-json")]
    [InlineData("null")]
    [InlineData("{}")]
    public void TryDeserializeMessage_InvalidPayload_ReturnsNullWithReason(string payload)
    {
        var (consumer, _) = CreateSut();

        var result = consumer.TryDeserializeMessage(Encoding.UTF8.GetBytes(payload), out var error);

        Assert.Null(result);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void GetRetryCount_ParsesSupportedHeaderTypes()
    {
        Assert.Equal(0, RabbitMqTopology.GetRetryCount(null));
        Assert.Equal(0, RabbitMqTopology.GetRetryCount(new BasicProperties()));

        Assert.Equal(2, RabbitMqTopology.GetRetryCount(new BasicProperties
        {
            Headers = new Dictionary<string, object?> { [RabbitMqTopology.RetryCountHeader] = 2 }
        }));

        Assert.Equal(3, RabbitMqTopology.GetRetryCount(new BasicProperties
        {
            Headers = new Dictionary<string, object?> { [RabbitMqTopology.RetryCountHeader] = 3L }
        }));

        Assert.Equal(1, RabbitMqTopology.GetRetryCount(new BasicProperties
        {
            Headers = new Dictionary<string, object?>
            {
                [RabbitMqTopology.RetryCountHeader] = Encoding.UTF8.GetBytes("1")
            }
        }));
    }
}
