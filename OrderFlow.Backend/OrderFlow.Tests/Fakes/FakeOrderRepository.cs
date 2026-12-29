using OrderFlow.Application.Interfaces.Repositories;
using OrderFlow.Domain.Entities;
using OrderFlow.Domain.Enums;

namespace OrderFlow.Tests.Fakes;

internal sealed class FakeOrderRepository : IOrderRepository
{
    private readonly Dictionary<Guid, Order> _orders = new();

    public int AddCallCount { get; private set; }
    public int UpdateCallCount { get; private set; }
    public List<OrderStatus> ObservedStatusesOnUpdate { get; } = new();

    public Task AddAsync(Order order, CancellationToken cancellationToken = default)
    {
        AddCallCount++;
        _orders[order.Id] = order;
        return Task.CompletedTask;
    }

    public Task<Order?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _orders.TryGetValue(id, out var order);
        return Task.FromResult(order);
    }

    public Task<IReadOnlyList<Order>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Order> result = _orders.Values
            .OrderByDescending(o => o.CreatedAt)
            .ToList();
        return Task.FromResult(result);
    }

    public Task UpdateAsync(Order order, CancellationToken cancellationToken = default)
    {
        UpdateCallCount++;
        ObservedStatusesOnUpdate.Add(order.Status);
        _orders[order.Id] = order;
        return Task.CompletedTask;
    }

    public void Seed(Order order)
    {
        _orders[order.Id] = order;
    }
}
