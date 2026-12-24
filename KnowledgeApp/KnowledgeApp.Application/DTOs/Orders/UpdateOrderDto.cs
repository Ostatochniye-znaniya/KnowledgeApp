namespace KnowledgeApp.Application.DTOs.Orders;

public sealed class UpdateOrderDto : CreateOrderDto
{
    public string? Number { get; set; }
    public DateOnly? OrderDate { get; set; }
    public string Version { get; set; } = string.Empty;
}
