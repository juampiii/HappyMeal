namespace Happymeal.API.Dtos;

/// <param name="IdToken">The Google ID token obtained by Google Identity Services.</param>
public sealed record GoogleSignInRequestDto(string? IdToken);

/// <param name="RefreshToken">The opaque refresh token received at sign-in or at the previous refresh.</param>
public sealed record RefreshSessionRequestDto(string? RefreshToken);

/// <param name="RefreshToken">The refresh token of the session to end.</param>
public sealed record SignOutRequestDto(string? RefreshToken);
