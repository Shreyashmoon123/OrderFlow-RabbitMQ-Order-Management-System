using OrderFlow.Application.DTOs.Orders;

namespace OrderFlow.Application.Interfaces.Services;

public interface IOrderService
{
    Task<OrderResponse> CreateOrderAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<OrderResponse?> GetOrderByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OrderResponse>> GetAllOrdersAsync(
        CancellationToken cancellationToken = default);
}