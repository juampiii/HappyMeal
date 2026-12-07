namespace Happymeal.Messaging;

public static class MessagingTopology
{
    /// <summary>Durable topic exchange. The routing key of a message is its type.</summary>
    public const string Exchange = "happymeal.events";

    public const string SchemaVersionHeader = "schema-version";
}
