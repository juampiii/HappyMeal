namespace Happymeal.Application.Common.Interfaces;

/// <summary>Identifies the household of the member who runs the current operation.</summary>
public interface ICurrentHousehold
{
    /// <summary>The household of the current member. Throws when the operation is not run by a member.</summary>
    Task<Guid> GetIdAsync(CancellationToken cancellationToken = default);
}
