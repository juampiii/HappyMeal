namespace Happymeal.Infrastructure.Outbox;

internal static class OutboxErrorCodes
{
    /// <summary>The message can never be delivered, so it is set aside without trying again.</summary>
    public const string Undeliverable = "outbox.undeliverable";
}
