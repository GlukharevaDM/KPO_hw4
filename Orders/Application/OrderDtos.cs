using Orders.Domain;

namespace Orders.Application;

public sealed record CreateOrderRequest(
    decimal Amount,
    string? Description = null);

public sealed record OrderDto(
    Guid Id,
    Guid UserId,
    decimal Amount,
    string Status,
    string Description,
    string PaymentReason,
    DateTimeOffset CreatedAt)
{
    public static OrderDto FromDomain(Order order)
    {
        return new OrderDto(
            order.Id.Value,
            order.UserId.Value,
            order.Amount.Rubles,
            order.Status.ToString(),
            order.Description,
            order.PaymentReason,
            order.CreatedAt);
    }
}
