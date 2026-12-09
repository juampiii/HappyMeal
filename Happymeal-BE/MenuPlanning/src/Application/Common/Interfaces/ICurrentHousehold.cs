namespace Happymeal.MenuPlanning.Application.Common.Interfaces;

/// <summary>The household of the member who runs the current operation, as the session token states it.</summary>
public interface ICurrentHousehold
{
    Guid Id { get; }

    /// <summary>Number of members of the household when the session token was issued.</summary>
    int Size { get; }
}
