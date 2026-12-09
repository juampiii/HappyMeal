namespace Happymeal.Application.Features.Auth;

/// <param name="RefreshToken">The raw refresh token. It is returned only once and never stored.</param>
public sealed record SessionDto(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    SessionMemberDto Member);

public sealed record SessionMemberDto(
    string Email,
    string? DisplayName);
