using Shared.Domain;

namespace Shared.Messaging;

public sealed record PaymentRequested(
    Guid MessageId,
    Guid OrderId,
    Guid UserId,
    long AmountMinor) : IEvent
{
    public void Validate()
    {
        if (MessageId == Guid.Empty ||
            OrderId == Guid.Empty ||
            UserId == Guid.Empty ||
            AmountMinor <= 0 ||
            AmountMinor > Money.MaxMinor)
        {
            throw new InvalidMessageException(
                "Invalid payment request.");
        }
    }
}
