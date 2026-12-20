namespace Shared.Messaging;

public sealed class InvalidMessageException(string message)
    : Exception(message)
{
}
