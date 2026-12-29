using System.ComponentModel.DataAnnotations;

namespace OrderFlow.Application.DTOs.Orders;

public class OrderItemRequest
{
    [Required(ErrorMessage = "Product name is required.")]
    [StringLength(150, ErrorMessage = "Product name cannot exceed 150 characters.")]
    public string ProductName { get; set; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = "Quantity must be greater than zero.")]
    public int Quantity { get; set; }

    [Range(typeof(decimal), "0.01", "9999999999999999.99", ErrorMessage = "Unit price must be greater than zero.")]
    public decimal UnitPrice { get; set; }
}