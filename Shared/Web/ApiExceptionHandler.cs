using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Npgsql;
using Shared.Domain;

namespace Shared.Web;

public sealed class ApiExceptionHandler(
    ILogger<ApiExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context,
        Exception exception,
        CancellationToken ct)
    {
        var (status, title) = exception switch
        {
            DomainException e => (400, e.Message),
            ApiException e => (e.StatusCode, e.Message),
            BadHttpRequestException e =>
                (e.StatusCode, "Invalid HTTP request."),
            NpgsqlException e when e.IsTransient =>
                (503, "Database temporarily unavailable."),
            _ => (500, "Internal server error.")
        };

        if (status >= 500)
            logger.LogError(exception,
                "Request failed with status {Status}.", status);

        await Results.Problem(
            title: title,
            statusCode: status).ExecuteAsync(context);

        return true;
    }
}
