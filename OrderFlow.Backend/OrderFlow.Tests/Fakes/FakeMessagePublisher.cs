using OrderFlow.Application.DTOs.Messaging;
using OrderFlow.Application.Interfaces.Messaging;

namespace OrderFlow.Tests.Fakes;

internal sealed class FakeMessagePublisher : IMessagePublisher
{
    public List<OrderCreatedMessage> PublishedMessages { get; } = new();
    public Exception? ExceptionToThrow { get; set; }

    public Task PublishOrderCreatedAsync(
        OrderCreatedMessage message,
        CancellationToken cancellationToken = default)
    {
        if (ExceptionToThrow != null)
            throw ExceptionToThrow;

        PublishedMessages.Add(message);
        return Task.CompletedTask;
    }
}
