using System.Net.Mail;
using Microsoft.Extensions.Logging;
using OrderFlow.Application.DTOs.Messaging;
using OrderFlow.Application.DTOs.Orders;
using OrderFlow.Application.Exceptions;
using OrderFlow.Application.Interfaces.Messaging;
using OrderFlow.Application.Interfaces.Repositories;
using OrderFlow.Application.Interfaces.Services;
using OrderFlow.Domain.Entities;
using OrderFlow.Domain.Enums;

namespace OrderFlow.Application.Services;

public class OrderService : IOrderService
{
    private const int MaxCustomerNameLength = 100;
    private const int MaxCustomerEmailLength = 150;
    private const int MaxProductNameLength = 150;
    private const decimal MaxDecimalAmount = 9999999999999999.99m;

    private readonly IOrderRepository _orderRepository;
    private readonly IMessagePublisher _messagePublisher;
    private readonly ILogger<OrderService> _logger;

    public OrderService(
        IOrderRepository orderRepository,
        IMessagePublisher messagePublisher,
        ILogger<OrderService> logger)
    {
        _orderRepository = orderRepository;
        _messagePublisher = messagePublisher;
        _logger = logger;
    }

    public async Task<OrderResponse> CreateOrderAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateCreateOrderRequest(request);

        var customerName = request.CustomerName.Trim();
        var customerEmail = request.CustomerEmail.Trim();

        var items = request.Items.Select(item => new OrderItem
        {
            Id = Guid.NewGuid(),
            ProductName = item.ProductName.Trim(),
            Quantity = item.Quantity,
            UnitPrice = item.UnitPrice
        }).ToList();

        decimal totalAmount;
        try
        {
            checked
            {
                totalAmount = items.Sum(item => item.LineTotal);
            }
        }
        catch (OverflowException)
        {
            throw new OrderValidationException(
                "Items",
                "Order total amount exceeds the supported maximum value.");
        }

        if (totalAmount > MaxDecimalAmount)
        {
            throw new OrderValidationException(
                "Items",
                "Order total amount exceeds the supported maximum value.");
        }

        var order = new Order
        {
            Id = Guid.NewGuid(),
            OrderNumber = $"ORD-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            CustomerName = customerName,
            CustomerEmail = customerEmail,
            TotalAmount = totalAmount,
            Status = OrderStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            Items = items
        };

        await _orderRepository.AddAsync(order, cancellationToken);

        _logger.LogInformation(
            "Order {OrderNumber} ({OrderId}) saved with status {Status} and total {TotalAmount}.",
            order.OrderNumber,
            order.Id,
            order.Status,
            order.TotalAmount);

        var message = new OrderCreatedMessage
        {
            OrderId = order.Id,
            OrderNumber = order.OrderNumber
        };

        try
        {
            await _messagePublisher.PublishOrderCreatedAsync(
                message,
                cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Order {OrderNumber} ({OrderId}) was persisted, but publishing OrderCreatedMessage failed.",
                order.OrderNumber,
                order.Id);

            throw;
        }

        return MapToResponse(order);
    }

    public async Task<OrderResponse?> GetOrderByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var order = await _orderRepository.GetByIdAsync(id, cancellationToken);

        return order == null ? null : MapToResponse(order);
    }

    public async Task<IReadOnlyList<OrderResponse>> GetAllOrdersAsync(
        CancellationToken cancellationToken = default)
    {
        var orders = await _orderRepository.GetAllAsync(cancellationToken);

        return orders.Select(MapToResponse).ToList();
    }

    private static void ValidateCreateOrderRequest(CreateOrderRequest request)
    {
        if (request == null)
        {
            throw new OrderValidationException("Request", "Order request body is required.");
        }

        var errors = new Dictionary<string, List<string>>();

        void AddError(string key, string message)
        {
            if (!errors.TryGetValue(key, out var list))
            {
                list = new List<string>();
                errors[key] = list;
            }

            list.Add(message);
        }

        var customerName = request.CustomerName?.Trim();
        if (string.IsNullOrWhiteSpace(customerName))
        {
            AddError(nameof(request.CustomerName), "Customer name is required.");
        }
        else if (customerName.Length > MaxCustomerNameLength)
        {
            AddError(
                nameof(request.CustomerName),
                $"Customer name cannot exceed {MaxCustomerNameLength} characters.");
        }

        var customerEmail = request.CustomerEmail?.Trim();
        if (string.IsNullOrWhiteSpace(customerEmail))
        {
            AddError(nameof(request.CustomerEmail), "Customer email is required.");
        }
        else if (customerEmail.Length > MaxCustomerEmailLength)
        {
            AddError(
                nameof(request.CustomerEmail),
                $"Customer email cannot exceed {MaxCustomerEmailLength} characters.");
        }
        else if (!IsValidEmail(customerEmail))
        {
            AddError(
                nameof(request.CustomerEmail),
                "Customer email must be a valid email address.");
        }

        if (request.Items == null || request.Items.Count == 0)
        {
            AddError(nameof(request.Items), "At least one order item is required.");
        }
        else
        {
            for (var i = 0; i < request.Items.Count; i++)
            {
                var item = request.Items[i];
                var prefix = $"Items[{i}]";

                if (item == null)
                {
                    AddError(prefix, "Order item cannot be null.");
                    continue;
                }

                var productName = item.ProductName?.Trim();
                if (string.IsNullOrWhiteSpace(productName))
                {
                    AddError($"{prefix}.{nameof(item.ProductName)}", "Product name is required.");
                }
                else if (productName.Length > MaxProductNameLength)
                {
                    AddError(
                        $"{prefix}.{nameof(item.ProductName)}",
                        $"Product name cannot exceed {MaxProductNameLength} characters.");
                }

                if (item.Quantity <= 0)
                {
                    AddError($"{prefix}.{nameof(item.Quantity)}", "Quantity must be greater than zero.");
                }

                if (item.UnitPrice <= 0)
                {
                    AddError($"{prefix}.{nameof(item.UnitPrice)}", "Unit price must be greater than zero.");
                }
                else if (item.UnitPrice > MaxDecimalAmount)
                {
                    AddError(
                        $"{prefix}.{nameof(item.UnitPrice)}",
                        "Unit price exceeds the supported maximum value.");
                }
            }
        }

        if (errors.Count > 0)
        {
            throw new OrderValidationException(
                errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray()));
        }
    }

    private static bool IsValidEmail(string email)
    {
        if (email.Any(char.IsWhiteSpace))
            return false;

        if (!MailAddress.TryCreate(email, out var address))
            return false;

        if (!string.Equals(address.Address, email, StringComparison.Ordinal))
            return false;

        var host = address.Host;
        return host.Contains('.') && !host.StartsWith('.') && !host.EndsWith('.');
    }

    private static OrderResponse MapToResponse(Order order)
    {
        return new OrderResponse
        {
            Id = order.Id,
            OrderNumber = order.OrderNumber,
            CustomerName = order.CustomerName,
            CustomerEmail = order.CustomerEmail,
            TotalAmount = order.TotalAmount,
            Status = order.Status,
            CreatedAt = order.CreatedAt,
            Items = order.Items.Select(item => new OrderItemResponse
            {
                Id = item.Id,
                ProductName = item.ProductName,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                LineTotal = item.LineTotal
            }).ToList()
        };
    }
}