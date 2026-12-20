using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using Shared.Infrastructure;

namespace Shared.Web;

public sealed class DatabaseHealthCheck(
    NpgsqlDataSource dataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(cancellationToken);

        await using var command =
            connection.Command("SELECT 1");

        await command.ExecuteScalarAsync(cancellationToken);

        return HealthCheckResult.Healthy();
    }
}
