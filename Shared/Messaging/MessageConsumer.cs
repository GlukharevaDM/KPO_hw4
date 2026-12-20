using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Shared.Messaging;

public sealed class MessageConsumer<T>(
    RabbitMq rabbit,
    string queue,
    IMessageHandler<T> handler,
    ILogger<MessageConsumer<T>> logger)
    : BackgroundService where T : class, IEvent
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var connection =
                    await rabbit.ConnectAsync(ct);

                await using var channel =
                    await connection.CreateChannelAsync(
                        cancellationToken: ct);

                await RabbitMq.DeclareAsync(channel, ct);

                while (!ct.IsCancellationRequested)
                {
                    var delivery = await channel.BasicGetAsync(
                        queue,
                        autoAck: false,
                        cancellationToken: ct);

                    if (delivery is null)
                    {
                        await Task.Delay(200, ct);
                        continue;
                    }

                    try
                    {
                        var message = JsonSerializer.Deserialize<T>(
                            delivery.Body.Span, Outbox.Json)
                            ?? throw new InvalidMessageException(
                                "Empty event.");

                        message.Validate();

                        if (!Guid.TryParse(
                                delivery.BasicProperties.MessageId,
                                out var headerId) ||
                            headerId != message.MessageId)
                        {
                            throw new InvalidMessageException(
                                "Message ID mismatch.");
                        }

                        await handler.HandleAsync(message, ct);
                    }
                    catch (Exception exception)
                        when (exception is JsonException
                            or InvalidMessageException)
                    {
                        logger.LogError(
                            exception,
                            "Invalid message moved to {Queue}.dead.",
                            queue);

                        await channel.BasicNackAsync(
                            delivery.DeliveryTag,
                            multiple: false,
                            requeue: false,
                            cancellationToken: ct);

                        continue;
                    }

                    await channel.BasicAckAsync(
                        delivery.DeliveryTag,
                        multiple: false,
                        cancellationToken: ct);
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
                    "Consumer of {Queue} will reconnect and retry.",
                    queue);

                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }
    }
}
