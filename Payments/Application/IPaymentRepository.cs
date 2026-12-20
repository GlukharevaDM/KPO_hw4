using Shared.Messaging;

namespace Payments.Application;

public interface IPaymentRepository
{
    Task ProcessAsync(
        PaymentRequested request,
        CancellationToken ct);
}
