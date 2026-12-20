using Orders.Domain;
using Shared.Domain;
using Shared.Web;

namespace Orders.Application;

public sealed class OrderService(IOrderRepository repository)
{
    public async Task<OrderDto> CreateAsync(
        Guid userId,
        CreateOrderRequest request,
        CancellationToken ct)
    {
        var order = Order.Create(
            new UserId(userId),
            Money.Positive(request.Amount),
            request.Description);

        await repository.SaveWithPaymentRequestAsync(order, ct);

        return OrderDto.FromDomain(order);
    }

    public async Task<OrderDto> GetAsync(
        Guid userId,
        Guid orderId,
        CancellationToken ct)
    {
        var order = await repository.GetAsync(
            new UserId(userId),
            new OrderId(orderId),
            ct)
            ?? throw new ApiException(404, "Order not found.");

        return OrderDto.FromDomain(order);
    }

    public async Task<IReadOnlyList<OrderDto>> ListAsync(
        Guid userId,
        CancellationToken ct)
    {
        var orders = await repository.ListAsync(
            new UserId(userId), ct);

        return orders.Select(OrderDto.FromDomain).ToArray();
    }
}
