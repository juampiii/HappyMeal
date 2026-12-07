using Happymeal.Common.Results;

namespace Happymeal.Application.Common.Interfaces;

public interface IUnitOfWork
{
    /// <summary>As <see cref="SaveEntitiesAsync"/>, and conflicts with the stored data are returned as errors too.</summary>
    Task<Result<bool>> TrySaveEntitiesAsync(CancellationToken cancellationToken = default);

    public IRecipeRepository RecipeRepository { get; }

    public IRefreshTokenRepository RefreshTokenRepository { get; }

    /// <summary>
    /// Dispatches the pending domain events and then saves, once, what changed and what their handlers added. A
    /// handler that fails stops it: its error is returned and nothing is saved. The value tells whether something
    /// was written.
    /// </summary>
    public Task<Result<bool>> SaveEntitiesAsync(CancellationToken cancellationToken = default);
}
