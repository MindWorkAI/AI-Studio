using System.Globalization;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// The IDs of materials: an m and the number of the material within its session, e.g., m1.
/// </summary>
/// <remarks>
/// Whoever finds a file by an ID takes its number first and builds the ID anew. An ID comes from a model, and must never
/// lead out of the folder of the materials.
/// </remarks>
public static class AgentMaterialId
{
    private const char PREFIX = 'm';

    /// <summary>
    /// The ID of the material with a number.
    /// </summary>
    /// <param name="number">The number, from 1.</param>
    /// <returns>The ID.</returns>
    public static string Of(int number) => string.Create(CultureInfo.InvariantCulture, $"{PREFIX}{number}");

    /// <summary>
    /// Reads the number out of an ID.
    /// </summary>
    /// <param name="id">The ID.</param>
    /// <param name="number">The number.</param>
    /// <returns>False when the text is no ID of a material.</returns>
    public static bool TryGetNumber(ReadOnlySpan<char> id, out int number)
    {
        number = 0;
        return id is [PREFIX, >= '1' and <= '9', ..] && int.TryParse(id[1..], NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }
}