using Npgsql;
using Orders.Application;
using Orders.Domain;
using Shared.Domain;
using Shared.Infrastructure;
using Shared.Messaging;

namespace Orders.Infrastructure;

public sealed class OrderRepository(
    NpgsqlDataSource dataSource) : IOrderRepository
{
    public const string Schema = """
        CREATE TABLE IF NOT EXISTS orders (
            id uuid PRIMARY KEY,
            user_id uuid NOT NULL,
            amount bigint NOT NULL CHECK (
                amount > 0 AND amount <= 100000000000000
            ),
            status text NOT NULL CHECK (
                status IN ('NEW', 'FINISHED', 'CANCELLED')
            ),
            description text NOT NULL,
            payment_reason text NOT NULL DEFAULT '',
            created_at timestamptz NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_orders_user
            ON orders(user_id, created_at DESC);
        """ + Outbox.Schema + Inbox.Schema;

    public async Task SaveWithPaymentRequestAsync(
        Order order,
        CancellationToken ct)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(ct);

        await using var tx =
            await connection.BeginTransactionAsync(ct);

        await using var insert = connection.Command("""
            INSERT INTO orders(
                id, user_id, amount, status,
                description, payment_reason, created_at
            )
            VALUES (
                @id, @user, @amount, @status,
                @description, @reason, @created
            )
            """,
            tx,
            ("id", order.Id.Value),
            ("user", order.UserId.Value),
            ("amount", order.Amount.Minor),
            ("status", order.Status.ToString()),
            ("description", order.Description),
            ("reason", order.PaymentReason),
            ("created", order.CreatedAt));

        await insert.ExecuteNonQueryAsync(ct);

        var message = new PaymentRequested(
            Guid.NewGuid(),
            order.Id.Value,
            order.UserId.Value,
            order.Amount.Minor);

        await Outbox.AddAsync(
            connection, tx, Queues.Requests, message, ct);

        await tx.CommitAsync(ct);
    }

    private const string Columns =
        "id, user_id, amount, status, description, payment_reason, created_at";

    private static Order Read(NpgsqlDataReader reader)
    {
        return new Order(
            new OrderId(reader.GetGuid(0)),
            new UserId(reader.GetGuid(1)),
            Money.FromMinor(reader.GetInt64(2)),
            Enum.Parse<OrderStatus>(reader.GetString(3)),
            reader.GetString(4),
            reader.GetString(5),
            new DateTimeOffset(reader.GetDateTime(6)));
    }

    public async Task<Order?> GetAsync(
        UserId userId,
        OrderId id,
        CancellationToken ct)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(ct);

        await using var command = connection.Command(
            $"SELECT {Columns} FROM orders WHERE id = @id AND user_id = @user",
            null,
            ("id", id.Value),
            ("user", userId.Value));

        await using var reader =
            await command.ExecuteReaderAsync(ct);

        return await reader.ReadAsync(ct)
            ? Read(reader)
            : null;
    }

    public async Task<IReadOnlyList<Order>> ListAsync(
        UserId userId,
        CancellationToken ct)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(ct);

        await using var command = connection.Command(
            $"SELECT {Columns} FROM orders WHERE user_id = @user ORDER BY created_at DESC, id",
            null,
            ("user", userId.Value));

        await using var reader =
            await command.ExecuteReaderAsync(ct);

        var orders = new List<Order>();

        while (await reader.ReadAsync(ct))
            orders.Add(Read(reader));

        return orders;
    }

    public async Task ApplyPaymentResultAsync(
        PaymentCompleted result,
        CancellationToken ct)
    {
        result.Validate();

        await using var connection =
            await dataSource.OpenConnectionAsync(ct);

        await using var tx =
            await connection.BeginTransactionAsync(ct);

        if (!await Inbox.TryAddAsync(
                connection, tx, result.MessageId, ct))
        {
            await tx.CommitAsync(ct);
            return;
        }

        string? status;

        await using (var select = connection.Command("""
            SELECT status FROM orders
            WHERE id = @id
                AND user_id = @user
                AND amount = @amount
            FOR UPDATE
            """,
            tx,
            ("id", result.OrderId),
            ("user", result.UserId),
            ("amount", result.AmountMinor)))
        {
            status = (string?)await select.ExecuteScalarAsync(ct);
        }

        if (status is null)
        {
            throw new InvalidMessageException(
                "Payment result does not match an existing order.");
        }

        var target = result.Success
            ? OrderStatus.FINISHED
            : OrderStatus.CANCELLED;

        if (status == nameof(OrderStatus.NEW))
        {
            await using var update = connection.Command("""
                UPDATE orders
                SET status = @status, payment_reason = @reason
                WHERE id = @id AND status = 'NEW'
                """,
                tx,
                ("status", target.ToString()),
                ("reason", result.Reason),
                ("id", result.OrderId));

            await update.ExecuteNonQueryAsync(ct);
        }
        else if (status != target.ToString())
        {
            throw new InvalidMessageException(
                "Conflicting payment result.");
        }

        await tx.CommitAsync(ct);
    }
}
