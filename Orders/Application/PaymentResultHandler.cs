using Shared.Messaging;

namespace Orders.Application;

public sealed class PaymentResultHandler(
    IOrderRepository repository)
    : IMessageHandler<PaymentCompleted>
{
    public Task HandleAsync(
        PaymentCompleted message,
        CancellationToken ct)
    {
        message.Validate();
        return repository.ApplyPaymentResultAsync(message, ct);
    }
}
