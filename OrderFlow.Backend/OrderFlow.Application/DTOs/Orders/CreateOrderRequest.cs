using System.ComponentModel.DataAnnotations;

namespace OrderFlow.Application.DTOs.Orders;

public class CreateOrderRequest
{
    [Required(ErrorMessage = "Customer name is required.")]
    [StringLength(100, ErrorMessage = "Customer name cannot exceed 100 characters.")]
    public string CustomerName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Customer email is required.")]
    [EmailAddress(ErrorMessage = "Customer email must be a valid email address.")]
    [StringLength(150, ErrorMessage = "Customer email cannot exceed 150 characters.")]
    public string CustomerEmail { get; set; } = string.Empty;

    [Required(ErrorMessage = "At least one order item is required.")]
    [MinLength(1, ErrorMessage = "At least one order item is required.")]
    public List<OrderItemRequest> Items { get; set; } = new();
}