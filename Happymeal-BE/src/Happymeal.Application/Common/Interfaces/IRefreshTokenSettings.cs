namespace Happymeal.Application.Common.Interfaces;

/// <summary>Configured policy for refresh tokens.</summary>
public interface IRefreshTokenSettings
{
    /// <summary>How long a newly issued refresh token stays valid.</summary>
    TimeSpan Lifetime { get; }
}
