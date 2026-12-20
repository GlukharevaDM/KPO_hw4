using Orders.Domain;
using Shared.Domain;
using Shared.Messaging;

namespace Orders.Application;

public interface IOrderRepository
{
    Task SaveWithPaymentRequestAsync(
        Order order,
        CancellationToken ct);

    Task<Order?> GetAsync(
        UserId userId,
        OrderId id,
        CancellationToken ct);

    Task<IReadOnlyList<Order>> ListAsync(
        UserId userId,
        CancellationToken ct);

    Task ApplyPaymentResultAsync(
        PaymentCompleted result,
        CancellationToken ct);
}
