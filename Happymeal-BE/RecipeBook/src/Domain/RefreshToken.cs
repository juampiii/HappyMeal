using Happymeal.Domain.Base;

namespace Happymeal.Domain;

/// <summary>
/// A long-lived credential that renews a member's session. Only the hash of the opaque token is stored.
/// It can be used once (rotation) and can be revoked.
/// </summary>
public sealed class RefreshToken : Entity, IAuditable
{
    public const int TokenHashMaxLength = 64;
    public const int DisplayNameMaxLength = 256;

    /// <summary>SHA-256 of the opaque token, base64url encoded. The raw token is never stored.</summary>
    public string TokenHash { get; private set; } = null!;

    public Guid MemberId { get; private set; }

    /// <summary>The member's display name at sign-in, carried over on rotation so a renewed session can show it.</summary>
    public string? DisplayName { get; private set; }

    public DateTimeOffset ExpiresOn { get; private set; }
    public DateTimeOffset? UsedOn { get; private set; }
    public DateTimeOffset? RevokedOn { get; private set; }

    public uint Revision { get; private set; }

    public DateTimeOffset CreatedOn { get; private set; }
    public string CreatedBy { get; private set; } = null!;
    public DateTimeOffset? ModifiedOn { get; private set; }
    public string? ModifiedBy { get; private set; }

    public static RefreshToken Issue(
        Guid id,
        Guid memberId,
        string tokenHash,
        string? displayName,
        DateTimeOffset expiresOn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tokenHash.Length, TokenHashMaxLength);

        return new RefreshToken(id)
        {
            TokenHash = tokenHash,
            MemberId = memberId,
            DisplayName = Truncate(displayName),
            ExpiresOn = expiresOn
        };
    }

    /// <summary>A token can be exchanged only while it is unused, not revoked and not expired.</summary>
    public bool IsActive(DateTimeOffset now)
    {
        return UsedOn is null && RevokedOn is null && ExpiresOn > now;
    }

    /// <summary>Marks the token as exchanged for a new one, so it cannot be used again.</summary>
    public void MarkUsed(DateTimeOffset now)
    {
        UsedOn ??= now;
    }

    /// <summary>Invalidates the token. Revoking twice keeps the first revocation time.</summary>
    public void Revoke(DateTimeOffset now)
    {
        RevokedOn ??= now;
    }

    private static string? Truncate(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return null;
        }

        var trimmed = displayName.Trim();
        return trimmed.Length <= DisplayNameMaxLength ? trimmed : trimmed[..DisplayNameMaxLength];
    }

    private RefreshToken(Guid id) : base(id)
    {
    }
}
