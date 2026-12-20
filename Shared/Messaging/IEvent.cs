namespace Shared.Messaging;

public interface IEvent
{
    Guid MessageId { get; }

    void Validate();
}
