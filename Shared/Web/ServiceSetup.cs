using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using Shared.Messaging;

namespace Shared.Web;

public static class ServiceSetup
{
    public static void AddMarketService<T>(
        this WebApplicationBuilder builder,
        string queue) where T : class, IEvent
    {
        var connection =
            builder.Configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException(
                "Database connection is required.");

        var broker =
            builder.Configuration["RabbitMq:Uri"]
            ?? throw new InvalidOperationException(
                "RabbitMq URI is required.");

        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<ApiExceptionHandler>();

        builder.Services.AddSingleton(
            _ => NpgsqlDataSource.Create(connection));

        builder.Services.AddSingleton(new RabbitMq(broker));

        builder.Services.AddHostedService<OutboxPublisher>();

        builder.Services.AddHostedService<MessageConsumer<T>>(sp =>
            new MessageConsumer<T>(
                sp.GetRequiredService<RabbitMq>(),
                queue,
                sp.GetRequiredService<IMessageHandler<T>>(),
                sp.GetRequiredService<ILogger<MessageConsumer<T>>>()));

        builder.Services
            .AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database");
    }
}
