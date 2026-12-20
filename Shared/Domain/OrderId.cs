namespace Shared.Domain;

public readonly record struct OrderId
{
    public Guid Value { get; }

    public OrderId(Guid value)
    {
        if (value == Guid.Empty)
            throw new DomainException("Order ID must not be empty.");

        Value = value;
    }

    public static OrderId New() => new(Guid.NewGuid());
}
