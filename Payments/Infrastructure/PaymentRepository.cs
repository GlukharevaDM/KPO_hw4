using Npgsql;
using Payments.Application;
using Shared.Infrastructure;
using Shared.Messaging;

namespace Payments.Infrastructure;

public sealed class PaymentRepository(
    NpgsqlDataSource dataSource)
    : IPaymentRepository
{
    public async Task ProcessAsync(
        PaymentRequested request,
        CancellationToken ct)
    {
        request.Validate();

        await using var connection =
            await dataSource.OpenConnectionAsync(ct);

        await using var tx =
            await connection.BeginTransactionAsync(ct);

        // Transport-level deduplication.
        if (!await Inbox.TryAddAsync(
                connection, tx, request.MessageId, ct))
        {
            await tx.CommitAsync(ct);
            return;
        }

        // Business-level deduplication.
        await using var claim = connection.Command("""
            INSERT INTO payments(order_id, user_id, amount)
            VALUES (@order, @user, @amount)
            ON CONFLICT (order_id) DO NOTHING
            """,
            tx,
            ("order", request.OrderId),
            ("user", request.UserId),
            ("amount", request.AmountMinor));

        if (await claim.ExecuteNonQueryAsync(ct) == 0)
        {
            await using var matching = connection.Command("""
                SELECT EXISTS(
                    SELECT 1 FROM payments
                    WHERE order_id = @order
                        AND user_id = @user
                        AND amount = @amount
                )
                """,
                tx,
                ("order", request.OrderId),
                ("user", request.UserId),
                ("amount", request.AmountMinor));

            if (await matching.ExecuteScalarAsync(ct) is not true)
            {
                throw new InvalidMessageException(
                    "Conflicting payment request for the same order.");
            }

            await tx.CommitAsync(ct);
            return;
        }

        // Atomic debit, safe against concurrent updates.
        await using var debit = connection.Command("""
            UPDATE accounts
            SET balance = balance - @amount
            WHERE user_id = @user AND balance >= @amount
            """,
            tx,
            ("amount", request.AmountMinor),
            ("user", request.UserId));

        var success = await debit.ExecuteNonQueryAsync(ct) == 1;

        var reason = success
            ? ""
            : "Insufficient funds or account not found.";

        await using var update = connection.Command("""
            UPDATE payments
            SET success = @success, reason = @reason
            WHERE order_id = @order
            """,
            tx,
            ("success", success),
            ("reason", reason),
            ("order", request.OrderId));

        await update.ExecuteNonQueryAsync(ct);

        var result = new PaymentCompleted(
            Guid.NewGuid(),
            request.OrderId,
            request.UserId,
            request.AmountMinor,
            success,
            reason);

        // Inbox, payment, debit and outbox are committed together.
        await Outbox.AddAsync(
            connection, tx, Queues.Results, result, ct);

        await tx.CommitAsync(ct);
    }
}
