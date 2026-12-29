namespace OrderFlow.Application.DTOs.Messaging;

public class OrderCreatedMessage
{
    public Guid OrderId { get; set; }

    public string OrderNumber { get; set; } = string.Empty;
}