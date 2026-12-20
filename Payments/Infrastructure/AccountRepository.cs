using Npgsql;
using Payments.Application;
using Payments.Domain;
using Shared.Domain;
using Shared.Infrastructure;
using Shared.Web;

namespace Payments.Infrastructure;

public sealed class AccountRepository(
    NpgsqlDataSource dataSource)
    : IAccountRepository
{
    public async Task<bool> CreateAsync(
        UserId userId,
        CancellationToken ct)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(ct);

        await using var command = connection.Command("""
            INSERT INTO accounts(user_id)
            VALUES (@user)
            ON CONFLICT (user_id) DO NOTHING
            """, null, ("user", userId.Value));

        return await command.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<Account?> GetAsync(
        UserId userId,
        CancellationToken ct)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(ct);

        await using var command = connection.Command("""
            SELECT balance FROM accounts
            WHERE user_id = @user
            """, null, ("user", userId.Value));

        var value = await command.ExecuteScalarAsync(ct);

        return value is long balance
            ? new Account(userId, Money.FromMinor(balance))
            : null;
    }

    public async Task<Account?> TopUpAsync(
        UserId userId,
        Money amount,
        CancellationToken ct)
    {
        if (amount.Minor <= 0)
            throw new DomainException("Amount must be positive.");

        await using var connection =
            await dataSource.OpenConnectionAsync(ct);

        await using var command = connection.Command("""
            UPDATE accounts
            SET balance = balance + @amount
            WHERE user_id = @user
                AND balance <= @max - @amount
            RETURNING balance
            """,
            null,
            ("amount", amount.Minor),
            ("user", userId.Value),
            ("max", Money.MaxMinor));

        var value = await command.ExecuteScalarAsync(ct);

        if (value is long balance)
            return new Account(userId, Money.FromMinor(balance));

        await using var exists = connection.Command("""
            SELECT EXISTS(
                SELECT 1 FROM accounts WHERE user_id = @user
            )
            """, null, ("user", userId.Value));

        if (await exists.ExecuteScalarAsync(ct) is true)
            throw new ApiException(409, "Balance limit exceeded.");

        return null;
    }
}
