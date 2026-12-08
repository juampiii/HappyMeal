namespace Happymeal.Common.IntegrationEvents;

/// <summary>
/// An event that leaves a service. It is sent as camelCase JSON, and each type declares how it is identified.
/// </summary>
public interface IIntegrationEvent
{
    /// <summary>Type of the message, which is also its routing key, for example <c>recipe.published</c>.</summary>
    static abstract string MessageType { get; }

    /// <summary>Version of the shape of the message.</summary>
    static abstract int SchemaVersion { get; }
}
