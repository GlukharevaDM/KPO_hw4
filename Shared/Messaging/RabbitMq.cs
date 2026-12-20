using RabbitMQ.Client;

namespace Shared.Messaging;

public sealed class RabbitMq(string uri)
{
    public Task<IConnection> ConnectAsync(CancellationToken ct)
    {
        var factory = new ConnectionFactory
        {
            Uri = new Uri(uri),
            AutomaticRecoveryEnabled = false,
            RequestedHeartbeat = TimeSpan.FromSeconds(15)
        };

        return factory.CreateConnectionAsync(ct);
    }

    public static async Task DeclareAsync(
        IChannel channel,
        CancellationToken ct)
    {
        foreach (var queue in new[] { Queues.Requests, Queues.Results })
        {
            await channel.QueueDeclareAsync(
                queue + ".dead",
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null,
                cancellationToken: ct);

            await channel.QueueDeclareAsync(
                queue,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: new Dictionary<string, object?>
                {
                    ["x-queue-type"] = "classic",
                    ["x-dead-letter-exchange"] = "",
                    ["x-dead-letter-routing-key"] = queue + ".dead"
                },
                cancellationToken: ct);
        }
    }
}
