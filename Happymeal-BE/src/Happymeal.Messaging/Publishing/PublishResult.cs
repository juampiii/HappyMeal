namespace Happymeal.Messaging.Publishing;

public enum PublishStatus
{
    /// <summary>The broker confirmed the message.</summary>
    Published,

    /// <summary>The broker is not configured or did not confirm. Publishing the message again later can work.</summary>
    TemporaryFailure,

    /// <summary>The message can never be sent. Publishing it again is useless.</summary>
    PermanentFailure
}

public sealed record PublishResult(
    PublishStatus Status,
    string? Error = null);
