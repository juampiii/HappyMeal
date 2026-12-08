namespace Happymeal.Messaging.Correlation;

/// <summary>
/// The id that follows one action across services. It is scoped: every scope, such as an HTTP request or a
/// run of a command, has an id of its own, except the scope that handles a message, which has the id of that
/// message.
/// </summary>
public interface ICorrelationContext
{
    Guid CorrelationId { get; }
}
