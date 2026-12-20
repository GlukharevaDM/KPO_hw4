using Shared.Messaging;

namespace Payments.Application;

public sealed class PaymentRequestHandler(
    IPaymentRepository repository)
    : IMessageHandler<PaymentRequested>
{
    public Task HandleAsync(
        PaymentRequested message,
        CancellationToken ct)
    {
        message.Validate();
        return repository.ProcessAsync(message, ct);
    }
}
