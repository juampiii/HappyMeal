namespace Happymeal.MenuPlanning.API.Dtos;

public sealed record ValidationErrorDto(
    string Code,
    IReadOnlyDictionary<string, object> Parameters);
