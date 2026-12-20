using Shared.Domain;

namespace Shared.Messaging;

public sealed record PaymentCompleted(
    Guid MessageId,
    Guid OrderId,
    Guid UserId,
    long AmountMinor,
    bool Success,
    string Reason) : IEvent
{
    public void Validate()
    {
        if (MessageId == Guid.Empty ||
            OrderId == Guid.Empty ||
            UserId == Guid.Empty ||
            AmountMinor <= 0 ||
            AmountMinor > Money.MaxMinor ||
            Reason is null ||
            Reason.Length > 300 ||
            (!Success && string.IsNullOrWhiteSpace(Reason)))
        {
            throw new InvalidMessageException(
                "Invalid payment result.");
        }
    }
}
