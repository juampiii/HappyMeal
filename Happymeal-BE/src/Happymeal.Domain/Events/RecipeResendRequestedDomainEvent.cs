using Happymeal.Domain.Base;

namespace Happymeal.Domain.Events;

/// <summary>The current state of the recipe has to be sent again. The recipe itself did not change.</summary>
public sealed record RecipeResendRequestedDomainEvent(Guid RecipeId) : DomainEvent;
