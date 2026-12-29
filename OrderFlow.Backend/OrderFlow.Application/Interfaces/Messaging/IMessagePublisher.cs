using OrderFlow.Application.DTOs.Messaging;

namespace OrderFlow.Application.Interfaces.Messaging;

public interface IMessagePublisher
{
    Task PublishOrderCreatedAsync(
        OrderCreatedMessage message,
        CancellationToken cancellationToken = default);
}