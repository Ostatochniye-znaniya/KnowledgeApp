using KnowledgeApp.API.Auth;
using KnowledgeApp.Application.DTOs.Orders;
using KnowledgeApp.Application.Services;
using KnowledgeApp.Application.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace KnowledgeApp.API.Controllers;

public class OrderController : DocumentControllerBase
{
    private readonly OrderService _orderService;

    public OrderController(OrderService orderService)
    {
        _orderService = orderService;
    }

    [HttpPost("/createOrder")]
    public Task<IResult> CreateOrder(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateOrderDto? request,
        CancellationToken cancellationToken) =>
        Execute(async () =>
        {
            var id = await _orderService.Create(request, cancellationToken);
            return Results.Json(new { id }, statusCode: StatusCodes.Status201Created);
        });

    [HttpGet("/getOrdersEssentials")]
    public Task<IResult> GetOrdersEssentials([FromQuery] string? status) =>
        Execute(async () => Results.Json(await _orderService.GetEssentials(status)));

    [HttpGet("/getOrderDetails/{id:int}")]
    public Task<IResult> GetOrderDetails(int id, CancellationToken cancellationToken) =>
        Execute(async () => Results.Json(await _orderService.GetDetails(id, cancellationToken)));

    [HttpPost("/startOrderProject/{id:int}")]
    public Task<IResult> StartOrderProject(int id, [FromBody] ProjectRequest request,
        [FromServices] OrderApprovalAccess access, CancellationToken ct) =>
        Execute(async () =>
        {
            await RequireLpr(access, ct);
            return Results.Json(await _orderService.StartProject(id, request.Version, ct));
        });

    public sealed record ProjectRequest(string Version);

    [HttpPut("/updateOrder/{id:int}")]
    public Task<IResult> UpdateOrder(int id, [FromBody] UpdateOrderDto request,
        [FromServices] OrderApprovalAccess access, CancellationToken ct) =>
        Execute(async () =>
        {
            await RequireLpr(access, ct);
            return Results.Json(await _orderService.Update(id, request, ct));
        });

    [HttpGet("/getOrder/{id:int}")]
    public Task<IResult> GetOrder(int id, CancellationToken ct) =>
        Execute(async () => DocumentFile(await _orderService.OpenFile(id, ct)));

    private async Task RequireLpr(OrderApprovalAccess access, CancellationToken ct)
    {
        if (!await access.IsAllowed(HttpContext, ct))
            throw new DocumentAccessException("Для работы с приказом нужны права ЛПР.");
    }
}
