using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client;

namespace Shared.Messaging;

public sealed class OutboxPublisher(
    NpgsqlDataSource dataSource,
    RabbitMq rabbit,
    ILogger<OutboxPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var connection =
                    await rabbit.ConnectAsync(ct);

                var options = new CreateChannelOptions(
                    publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true);

                await using var channel =
                    await connection.CreateChannelAsync(options, ct);

                await RabbitMq.DeclareAsync(channel, ct);

                while (!ct.IsCancellationRequested)
                {
                    var sent = await Outbox.PublishNextAsync(
                        dataSource,
                        async (message, token) =>
                        {
                            using var timeout =
                                CancellationTokenSource
                                    .CreateLinkedTokenSource(token);

                            timeout.CancelAfter(TimeSpan.FromSeconds(10));

                            var properties = new BasicProperties
                            {
                                Persistent = true,
                                MessageId = message.Id.ToString(),
                                ContentType = "application/json"
                            };

                            await channel.BasicPublishAsync(
                                exchange: "",
                                routingKey: message.Queue,
                                mandatory: true,
                                basicProperties: properties,
                                body: Encoding.UTF8.GetBytes(message.Payload),
                                cancellationToken: timeout.Token);

                            logger.LogInformation(
                                "Broker confirmed {MessageId} to {Queue}.",
                                message.Id, message.Queue);
                        },
                        ct);

                    if (!sent)
                        await Task.Delay(250, ct);
                }
            }
            catch (OperationCanceledException)
                when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Outbox publisher will reconnect and retry.");

                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }
    }
}
