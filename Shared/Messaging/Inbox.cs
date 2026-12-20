using Npgsql;
using Shared.Infrastructure;

namespace Shared.Messaging;

public static class Inbox
{
    public const string Schema = """
        CREATE TABLE IF NOT EXISTS inbox (
            message_id uuid PRIMARY KEY,
            processed_at timestamptz NOT NULL DEFAULT now()
        );
        """;

    public static async Task<bool> TryAddAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction tx,
        Guid messageId,
        CancellationToken ct)
    {
        await using var command = connection.Command("""
            INSERT INTO inbox(message_id)
            VALUES (@id)
            ON CONFLICT (message_id) DO NOTHING
            """, tx, ("id", messageId));

        return await command.ExecuteNonQueryAsync(ct) == 1;
    }
}
