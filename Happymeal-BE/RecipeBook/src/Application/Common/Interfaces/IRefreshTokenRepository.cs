using Happymeal.Domain;

namespace Happymeal.Application.Common.Interfaces;

public interface IRefreshTokenRepository
{
    /// <summary>Finds the token with this hash. The returned entity is tracked so it can be updated.</summary>
    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    void Add(RefreshToken refreshToken);
}
