using Shared.Domain;

namespace Orders.Domain;

public sealed record Order(
    OrderId Id,
    UserId UserId,
    Money Amount,
    OrderStatus Status,
    string Description,
    string PaymentReason,
    DateTimeOffset CreatedAt)
{
    public static Order Create(
        UserId userId,
        Money amount,
        string? description)
    {
        if (userId.Value == Guid.Empty || amount.Minor <= 0)
            throw new DomainException("Invalid order.");

        var text = description?.Trim() ?? "";

        if (text.Length > 500)
            throw new DomainException("Description is too long.");

        return new Order(
            OrderId.New(),
            userId,
            amount,
            OrderStatus.NEW,
            text,
            "",
            DateTimeOffset.UtcNow);
    }
}
