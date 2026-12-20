using Microsoft.AspNetCore.Mvc;
using Orders.Application;

namespace Orders;

public static class OrderEndpoints
{
    public static void MapOrders(this WebApplication app)
    {
        var group = app.MapGroup("/orders");

        group.MapPost("/", async (
            [FromQuery(Name = "user_id")] Guid userId,
            CreateOrderRequest request,
            OrderService service,
            CancellationToken ct) =>
        {
            var order = await service.CreateAsync(
                userId, request, ct);

            return Results.Accepted(
                $"/orders/{order.Id}?user_id={userId}",
                order);
        });

        group.MapGet("/", async (
            [FromQuery(Name = "user_id")] Guid userId,
            OrderService service,
            CancellationToken ct) =>
            Results.Ok(await service.ListAsync(userId, ct)));

        group.MapGet("/{id:guid}", async (
            Guid id,
            [FromQuery(Name = "user_id")] Guid userId,
            OrderService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetAsync(userId, id, ct)));
    }
}
