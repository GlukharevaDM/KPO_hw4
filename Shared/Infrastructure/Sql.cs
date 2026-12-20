using Npgsql;

namespace Shared.Infrastructure;

public static class Sql
{
    public static NpgsqlCommand Command(
        this NpgsqlConnection connection,
        string sql,
        NpgsqlTransaction? transaction = null,
        params (string Name, object Value)[] parameters)
    {
        var command = new NpgsqlCommand(
            sql, connection, transaction);

        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);

        return command;
    }

    public static async Task InitializeAsync(
        NpgsqlDataSource dataSource,
        string schema,
        CancellationToken ct = default)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(ct);

        await using var tx =
            await connection.BeginTransactionAsync(ct);

        await using var guard = connection.Command(
            "SELECT pg_advisory_xact_lock(4042026)", tx);

        await guard.ExecuteNonQueryAsync(ct);

        await using var command =
            connection.Command(schema, tx);

        await command.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
    }
}
