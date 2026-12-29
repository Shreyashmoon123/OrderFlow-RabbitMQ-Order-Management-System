using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Logging.Abstractions;
using OrderFlow.Application.DTOs.Orders;
using OrderFlow.Application.Exceptions;
using OrderFlow.Application.Services;
using OrderFlow.Domain.Enums;
using OrderFlow.Tests.Fakes;
using Xunit;

namespace OrderFlow.Tests;

public class OrderServiceTests
{
    private static (OrderService Service, FakeOrderRepository Repo, FakeMessagePublisher Publisher) CreateSut()
    {
        var repo = new FakeOrderRepository();
        var publisher = new FakeMessagePublisher();
        var service = new OrderService(repo, publisher, NullLogger<OrderService>.Instance);
        return (service, repo, publisher);
    }

    [Fact]
    public async Task CreateOrderAsync_ValidRequest_PersistsOrderPublishesMessageAndReturnsResponse()
    {
        var (service, repo, publisher) = CreateSut();
        var request = new CreateOrderRequest
        {
            CustomerName = "  Jane Doe  ",
            CustomerEmail = "  jane.doe@example.com  ",
            Items =
            [
                new OrderItemRequest
                {
                    ProductName = "  Mechanical Keyboard  ",
                    Quantity = 2,
                    UnitPrice = 125.50m
                }
            ]
        };

        var result = await service.CreateOrderAsync(request);

        Assert.NotEqual(Guid.Empty, result.Id);
        Assert.StartsWith("ORD-", result.OrderNumber);
        Assert.Equal("Jane Doe", result.CustomerName);
        Assert.Equal("jane.doe@example.com", result.CustomerEmail);
        Assert.Equal(OrderStatus.Pending, result.Status);
        Assert.Equal(251.00m, result.TotalAmount);
        Assert.Single(result.Items);
        Assert.Equal("Mechanical Keyboard", result.Items[0].ProductName);
        Assert.Equal(251.00m, result.Items[0].LineTotal);

        Assert.Equal(1, repo.AddCallCount);
        var saved = await repo.GetByIdAsync(result.Id);
        Assert.NotNull(saved);
        Assert.Equal(result.TotalAmount, saved.TotalAmount);

        var published = Assert.Single(publisher.PublishedMessages);
        Assert.Equal(result.Id, published.OrderId);
        Assert.Equal(result.OrderNumber, published.OrderNumber);
    }

    [Fact]
    public async Task CreateOrderAsync_MultipleItems_CalculatesTotalAccurately()
    {
        var (service, _, _) = CreateSut();
        var request = new CreateOrderRequest
        {
            CustomerName = "Alex Smith",
            CustomerEmail = "alex@example.com",
            Items =
            [
                new OrderItemRequest { ProductName = "Monitor", Quantity = 2, UnitPrice = 299.99m },
                new OrderItemRequest { ProductName = "USB-C Cable", Quantity = 3, UnitPrice = 14.50m },
                new OrderItemRequest { ProductName = "Mousepad", Quantity = 1, UnitPrice = 19.25m }
            ]
        };

        var result = await service.CreateOrderAsync(request);

        Assert.Equal(599.98m, result.Items[0].LineTotal);
        Assert.Equal(43.50m, result.Items[1].LineTotal);
        Assert.Equal(19.25m, result.Items[2].LineTotal);
        Assert.Equal(662.73m, result.TotalAmount);
    }

    [Fact]
    public async Task CreateOrderAsync_InvalidFields_ThrowsOrderValidationExceptionWithAllErrors()
    {
        var (service, repo, publisher) = CreateSut();
        var request = new CreateOrderRequest
        {
            CustomerName = "   ",
            CustomerEmail = "not-an-email",
            Items =
            [
                new OrderItemRequest
                {
                    ProductName = "",
                    Quantity = 0,
                    UnitPrice = -10m
                }
            ]
        };

        var ex = await Assert.ThrowsAsync<OrderValidationException>(() => service.CreateOrderAsync(request));

        Assert.Contains("CustomerName", ex.Errors.Keys);
        Assert.Contains("CustomerEmail", ex.Errors.Keys);
        Assert.Contains("Items[0].ProductName", ex.Errors.Keys);
        Assert.Contains("Items[0].Quantity", ex.Errors.Keys);
        Assert.Contains("Items[0].UnitPrice", ex.Errors.Keys);

        Assert.Equal(0, repo.AddCallCount);
        Assert.Empty(publisher.PublishedMessages);
    }

    [Theory]
    [InlineData("")]
    [InlineData("plainaddress")]
    [InlineData("user@")]
    [InlineData("@example.com")]
    [InlineData("user@domain")]
    [InlineData("user name@example.com")]
    public async Task CreateOrderAsync_InvalidEmailFormat_ThrowsValidationException(string email)
    {
        var (service, repo, publisher) = CreateSut();
        var request = new CreateOrderRequest
        {
            CustomerName = "Valid Name",
            CustomerEmail = email,
            Items = [new OrderItemRequest { ProductName = "Item", Quantity = 1, UnitPrice = 10m }]
        };

        var ex = await Assert.ThrowsAsync<OrderValidationException>(() => service.CreateOrderAsync(request));

        Assert.Contains("CustomerEmail", ex.Errors.Keys);
        Assert.Equal(0, repo.AddCallCount);
        Assert.Empty(publisher.PublishedMessages);
    }

    [Fact]
    public async Task CreateOrderAsync_EmptyItems_ThrowsValidationException()
    {
        var (service, repo, publisher) = CreateSut();
        var request = new CreateOrderRequest
        {
            CustomerName = "Valid Name",
            CustomerEmail = "valid@example.com",
            Items = []
        };

        var ex = await Assert.ThrowsAsync<OrderValidationException>(() => service.CreateOrderAsync(request));

        Assert.Contains("Items", ex.Errors.Keys);
        Assert.Equal(0, repo.AddCallCount);
        Assert.Empty(publisher.PublishedMessages);
    }

    [Fact]
    public async Task CreateOrderAsync_NullRequest_ThrowsValidationException()
    {
        var (service, repo, publisher) = CreateSut();

        await Assert.ThrowsAsync<OrderValidationException>(() => service.CreateOrderAsync(null!));

        Assert.Equal(0, repo.AddCallCount);
        Assert.Empty(publisher.PublishedMessages);
    }

    [Fact]
    public async Task GetOrderByIdAsync_MissingOrder_ReturnsNull()
    {
        var (service, _, _) = CreateSut();

        var result = await service.GetOrderByIdAsync(Guid.NewGuid());

        Assert.Null(result);
    }

    [Fact]
    public async Task CreateOrderAsync_PublisherThrows_PropagatesExceptionAfterPersisting()
    {
        var (service, repo, publisher) = CreateSut();
        publisher.ExceptionToThrow = new InvalidOperationException("Broker unavailable");

        var request = new CreateOrderRequest
        {
            CustomerName = "Jane Doe",
            CustomerEmail = "jane@example.com",
            Items = [new OrderItemRequest { ProductName = "Laptop", Quantity = 1, UnitPrice = 999m }]
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateOrderAsync(request));
        Assert.Equal(1, repo.AddCallCount);
    }

    [Fact]
    public void CreateOrderRequest_DataAnnotations_RejectsInvalidValues()
    {
        var request = new CreateOrderRequest
        {
            CustomerName = "",
            CustomerEmail = "invalid",
            Items = []
        };

        var results = new List<ValidationResult>();
        var isValid = Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            results,
            validateAllProperties: true);

        Assert.False(isValid);
        Assert.Contains(results, r => r.MemberNames.Contains(nameof(CreateOrderRequest.CustomerName)));
        Assert.Contains(results, r => r.MemberNames.Contains(nameof(CreateOrderRequest.CustomerEmail)));
        Assert.Contains(results, r => r.MemberNames.Contains(nameof(CreateOrderRequest.Items)));
    }
}
