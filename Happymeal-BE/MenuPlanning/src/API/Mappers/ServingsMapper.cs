using System.Text.Json;

namespace Happymeal.MenuPlanning.API.Mappers;

internal static class ServingsMapper
{
    /// <summary>
    /// The servings of a body. Absent or null is null. A number that is not an integer, or any other JSON value, is
    /// 0, which validation refuses as below 1 with the code of servings that are not positive.
    /// </summary>
    public static int? Read(JsonElement? servings)
    {
        if (servings is null or { ValueKind: JsonValueKind.Undefined or JsonValueKind.Null })
        {
            return null;
        }

        return servings.Value is { ValueKind: JsonValueKind.Number } number && number.TryGetInt32(out var value)
            ? value
            : 0;
    }
}
