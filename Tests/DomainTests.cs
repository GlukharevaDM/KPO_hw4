using Orders.Domain;
using Shared.Domain;
using Shared.Messaging;
using Xunit;

namespace Tests;

public sealed class DomainTests
{
    [Theory]
    [InlineData("0.01", 1)]
    [InlineData("12.34", 1234)]
    [InlineData("1000", 100000)]
    [InlineData("1000000000000", Money.MaxMinor)]
    public void Money_UsesExactMinorUnits(string text, long expected)
    {
        var value = decimal.Parse(
            text,
            System.Globalization.CultureInfo.InvariantCulture);

        var money = Money.Positive(value);

        Assert.Equal(expected, money.Minor);
        Assert.Equal(value, money.Rubles);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("0.001")]
    [InlineData("1.234")]
    [InlineData("1000000000001")]
    public void Money_RejectsInvalidAmounts(string text)
    {
        var value = decimal.Parse(
            text,
            System.Globalization.CultureInfo.InvariantCulture);

        Assert.Throws<DomainException>(
            () => Money.Positive(value));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(Money.MaxMinor + 1)]
    public void Money_RejectsOutOfRange(long amount)
    {
        Assert.Throws<DomainException>(
            () => Money.FromMinor(amount));
    }

    [Fact]
    public void Identifiers_RejectEmptyAndPreserveValue()
    {
        Assert.Throws<DomainException>(
            () => new UserId(Guid.Empty));

        Assert.Throws<DomainException>(
            () => new OrderId(Guid.Empty));

        var id = Guid.NewGuid();

        Assert.Equal(id, new UserId(id).Value);
        Assert.Equal(id, new OrderId(id).Value);
        Assert.NotEqual(Guid.Empty, OrderId.New().Value);
    }

    [Fact]
    public void Order_StartsWithNewStatus()
    {
        var user = new UserId(Guid.NewGuid());

        var order = Order.Create(
            user, Money.Positive(5.5m), " notebook ");

        Assert.Equal(user, order.UserId);
        Assert.Equal(OrderStatus.NEW, order.Status);
        Assert.Equal(550L, order.Amount.Minor);
        Assert.Equal("notebook", order.Description);
        Assert.Equal("", order.PaymentReason);
    }

    [Fact]
    public void Order_RejectsInvalidData()
    {
        var user = new UserId(Guid.NewGuid());

        Assert.Throws<DomainException>(
            () => Order.Create(
                user, Money.Positive(1), new string('a', 501)));

        Assert.Throws<DomainException>(
            () => Order.Create(user, default, null));

        Assert.Throws<DomainException>(
            () => Order.Create(default, Money.Positive(1), null));
    }

    [Fact]
    public void Order_AllowsMissingDescription()
    {
        var order = Order.Create(
            new UserId(Guid.NewGuid()),
            Money.Positive(1),
            null);

        Assert.Equal("", order.Description);
    }

    [Fact]
    public void PaymentRequest_ValidatesFields()
    {
        var valid = new PaymentRequested(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            100);

        valid.Validate();

        Assert.Throws<InvalidMessageException>(() =>
            (valid with { MessageId = Guid.Empty }).Validate());

        Assert.Throws<InvalidMessageException>(() =>
            (valid with { OrderId = Guid.Empty }).Validate());

        Assert.Throws<InvalidMessageException>(() =>
            (valid with { UserId = Guid.Empty }).Validate());

        Assert.Throws<InvalidMessageException>(() =>
            (valid with { AmountMinor = 0 }).Validate());

        Assert.Throws<InvalidMessageException>(() =>
            (valid with {
                AmountMinor = Money.MaxMinor + 1
            }).Validate());
    }

    [Fact]
    public void PaymentCompleted_ValidatesFields()
    {
        var valid = new PaymentCompleted(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            100,
            true,
            "");

        valid.Validate();

        (valid with {
            Success = false,
            Reason = "Insufficient funds"
        }).Validate();

        Assert.Throws<InvalidMessageException>(() =>
            (valid with { Success = false }).Validate());

        Assert.Throws<InvalidMessageException>(() =>
            (valid with { AmountMinor = -1 }).Validate());

        Assert.Throws<InvalidMessageException>(() =>
            (valid with { OrderId = Guid.Empty }).Validate());

        Assert.Throws<InvalidMessageException>(() =>
            (valid with { Reason = new string('a', 301) }).Validate());
    }
}
