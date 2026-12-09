namespace Happymeal.Application.Common.Interfaces;

/// <summary>Issues the API's own short-lived access tokens.</summary>
public interface IAccessTokenIssuer
{
    AccessToken Issue(
        Guid memberId,
        string email,
        Guid householdId,
        int householdSize);
}

/// <param name="Value">The signed token. Never log it.</param>
public sealed record AccessToken(
    string Value,
    DateTimeOffset ExpiresAt);
