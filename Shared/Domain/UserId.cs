namespace Shared.Domain;

public readonly record struct UserId
{
    public Guid Value { get; }

    public UserId(Guid value)
    {
        if (value == Guid.Empty)
            throw new DomainException("User ID must not be empty.");

        Value = value;
    }
}
