namespace Happymeal.Messaging.RabbitMq;

public static class MessagingTopology
{
    /// <summary>Durable topic exchange. The routing key of a message is its type.</summary>
    public const string Exchange = "happymeal.events";

    public const string SchemaVersionHeader = "schema-version";

    /// <summary>The durable queue of a consumer, for example <c>planner.recipe-published</c>.</summary>
    public static string ConsumerQueue(
        string service,
        string messageType)
    {
        return $"{service}.{messageType.Replace('.', '-')}";
    }

    /// <summary>The durable queue that keeps the messages a consumer could not handle.</summary>
    public static string FailedQueue(string queue)
    {
        return $"{queue}.failed";
    }
}
