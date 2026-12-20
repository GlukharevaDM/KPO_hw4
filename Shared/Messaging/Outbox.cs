using System.Text.Json;
using Npgsql;
using Shared.Infrastructure;

namespace Shared.Messaging;

public sealed record OutboxMessage(
    Guid Id,
    string Queue,
    string Payload);

public static class Outbox
{
    public const string Schema = """
        CREATE TABLE IF NOT EXISTS outbox (
            id uuid PRIMARY KEY,
            queue text NOT NULL,
            payload text NOT NULL,
            created_at timestamptz NOT NULL DEFAULT now(),
            sent_at timestamptz
        );

        CREATE INDEX IF NOT EXISTS ix_outbox_pending
            ON outbox(created_at)
            WHERE sent_at IS NULL;
        """;

    public static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web);

    public static async Task AddAsync<T>(
        NpgsqlConnection connection,
        NpgsqlTransaction tx,
        string queue,
        T message,
        CancellationToken ct) where T : IEvent
    {
        message.Validate();

        await using var command = connection.Command("""
            INSERT INTO outbox(id, queue, payload)
            VALUES (@id, @queue, @payload)
            """,
            tx,
            ("id", message.MessageId),
            ("queue", queue),
            ("payload", JsonSerializer.Serialize(message, Json)));

        await command.ExecuteNonQueryAsync(ct);
    }

    public static async Task<bool> PublishNextAsync(
        NpgsqlDataSource dataSource,
        Func<OutboxMessage, CancellationToken, Task> publish,
        CancellationToken ct)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(ct);

        await using var tx =
            await connection.BeginTransactionAsync(ct);

        OutboxMessage? message = null;

        await using (var command = connection.Command("""
            SELECT id, queue, payload FROM outbox
            WHERE sent_at IS NULL
            ORDER BY created_at, id
            LIMIT 1 FOR UPDATE SKIP LOCKED
            """, tx))
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            if (await reader.ReadAsync(ct))
            {
                message = new OutboxMessage(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.GetString(2));
            }
        }

        if (message is null)
        {
            await tx.CommitAsync(ct);
            return false;
        }

        await publish(message, ct);

        await using var update = connection.Command("""
            UPDATE outbox SET sent_at = now()
            WHERE id = @id
            """, tx, ("id", message.Id));

        await update.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);

        return true;
    }
}
