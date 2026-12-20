using Orders.Application;
using Orders.Domain;
using Payments.Application;
using Payments.Domain;
using Shared.Domain;
using Shared.Messaging;
using Shared.Web;
using Xunit;

namespace Tests;

public sealed class ApplicationTests
{
    private static readonly CancellationToken Ct =
        CancellationToken.None;

    [Fact]
    public async Task OrderService_CreatesAndListsUserOrders()
    {
        var repository = new FakeOrders();
        var service = new OrderService(repository);
        var user = Guid.NewGuid();

        var order = await service.CreateAsync(
            user, new(12.50m, "book"), Ct);

        Assert.Equal("NEW", order.Status);
        Assert.Equal(12.50m, order.Amount);
        Assert.Single(repository.Items);

        Assert.Equal(
            order,
            await service.GetAsync(user, order.Id, Ct));

        Assert.Single(await service.ListAsync(user, Ct));

        Assert.Empty(
            await service.ListAsync(Guid.NewGuid(), Ct));

        var error = await Assert.ThrowsAsync<ApiException>(
            () => service.GetAsync(Guid.NewGuid(), order.Id, Ct));

        Assert.Equal(404, error.StatusCode);
    }

    [Fact]
    public async Task OrderService_InvalidAmountIsNotSaved()
    {
        var repository = new FakeOrders();

        var service = new OrderService(repository);

        await Assert.ThrowsAsync<DomainException>(
            () => service.CreateAsync(Guid.NewGuid(), new(0), Ct));

        Assert.Empty(repository.Items);
    }

    [Fact]
    public async Task ResultHandler_DelegatesValidatedEvent()
    {
        var repository = new FakeOrders();

        var handler = new PaymentResultHandler(repository);

        var result = new PaymentCompleted(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            100,
            true,
            "");

        await handler.HandleAsync(result, Ct);

        Assert.Equal(result, repository.LastResult);
    }

    [Fact]
    public async Task AccountService_CreateTopUpAndRead()
    {
        var service = new AccountService(new FakeAccounts());

        var user = Guid.NewGuid();

        Assert.Equal(
            0m,
            (await service.CreateAsync(user, Ct)).Balance);

        Assert.Equal(
            9.99m,
            (await service.TopUpAsync(user, new(9.99m), Ct)).Balance);

        Assert.Equal(
            9.99m,
            (await service.GetAsync(user, Ct)).Balance);

        var error = await Assert.ThrowsAsync<ApiException>(
            () => service.CreateAsync(user, Ct));

        Assert.Equal(409, error.StatusCode);
    }

    [Fact]
    public async Task AccountService_MissingAccountThrows()
    {
        var service = new AccountService(new FakeAccounts());

        var user = Guid.NewGuid();

        var getError = await Assert.ThrowsAsync<ApiException>(
            () => service.GetAsync(user, Ct));

        var topUpError = await Assert.ThrowsAsync<ApiException>(
            () => service.TopUpAsync(user, new(2), Ct));

        Assert.Equal(404, getError.StatusCode);
        Assert.Equal(404, topUpError.StatusCode);

        await Assert.ThrowsAsync<DomainException>(
            () => service.TopUpAsync(user, new(-2), Ct));
    }

    [Fact]
    public async Task RequestHandler_DelegatesValidatedEvent()
    {
        var repository = new FakePayments();

        var handler = new PaymentRequestHandler(repository);

        var message = new PaymentRequested(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            100);

        await handler.HandleAsync(message, Ct);

        Assert.Equal(message, repository.Last);

        await Assert.ThrowsAsync<InvalidMessageException>(
            () => handler.HandleAsync(
                message with { AmountMinor = 0 }, Ct));
    }

    private sealed class FakeOrders : IOrderRepository
    {
        public List<Order> Items { get; } = new();

        public PaymentCompleted? LastResult { get; private set; }

        public Task SaveWithPaymentRequestAsync(
            Order order, CancellationToken ct)
        {
            Items.Add(order);
            return Task.CompletedTask;
        }

        public Task<Order?> GetAsync(
            UserId userId,
            OrderId id,
            CancellationToken ct)
        {
            return Task.FromResult(
                Items.SingleOrDefault(
                    o => o.UserId == userId && o.Id == id));
        }

        public Task<IReadOnlyList<Order>> ListAsync(
            UserId userId,
            CancellationToken ct)
        {
            return Task.FromResult<IReadOnlyList<Order>>(
                Items.Where(o => o.UserId == userId).ToArray());
        }

        public Task ApplyPaymentResultAsync(
            PaymentCompleted result,
            CancellationToken ct)
        {
            LastResult = result;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAccounts : IAccountRepository
    {
        private readonly Dictionary<UserId, Account>
            _accounts = new();

        public Task<bool> CreateAsync(
            UserId userId,
            CancellationToken ct)
        {
            return Task.FromResult(_accounts.TryAdd(
                userId,
                new Account(userId, Money.FromMinor(0))));
        }

        public Task<Account?> GetAsync(
            UserId userId,
            CancellationToken ct)
        {
            return Task.FromResult(
                _accounts.GetValueOrDefault(userId));
        }

        public Task<Account?> TopUpAsync(
            UserId userId,
            Money amount,
            CancellationToken ct)
        {
            if (!_accounts.TryGetValue(userId, out var account))
                return Task.FromResult<Account?>(null);

            account = account with
            {
                Balance = Money.FromMinor(
                    account.Balance.Minor + amount.Minor)
            };

            _accounts[userId] = account;

            return Task.FromResult<Account?>(account);
        }
    }

    private sealed class FakePayments : IPaymentRepository
    {
        public PaymentRequested? Last { get; private set; }

        public Task ProcessAsync(
            PaymentRequested request,
            CancellationToken ct)
        {
            Last = request;

            return Task.CompletedTask;
        }
    }
}
