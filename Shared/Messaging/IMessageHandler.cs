namespace Shared.Messaging;

public interface IMessageHandler<in T>
    where T : IEvent
{
    Task HandleAsync(T message, CancellationToken ct);
}
