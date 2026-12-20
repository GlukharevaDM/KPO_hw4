namespace Shared.Domain;

public readonly record struct Money
{
    public const long MaxMinor = 100_000_000_000_000L;

    public long Minor { get; }

    public decimal Rubles => Minor / 100m;

    private Money(long minor)
    {
        Minor = minor;
    }

    public static Money Positive(decimal rubles)
    {
        if (rubles <= 0 || rubles > MaxMinor / 100m)
            throw new DomainException("Invalid amount.");

        var minor = rubles * 100m;

        if (minor != decimal.Truncate(minor))
            throw new DomainException(
                "Amount must have at most two decimal places.");

        return new Money((long)minor);
    }

    public static Money FromMinor(long minor)
    {
        if (minor < 0 || minor > MaxMinor)
            throw new DomainException("Invalid monetary value.");

        return new Money(minor);
    }
}
