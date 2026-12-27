using System.Globalization;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// The IDs of calculation results: an r and the number of the result within its chat, e.g., r1.
/// </summary>
/// <remarks>
/// Whoever finds a file by an ID takes its number first and builds the ID anew. An ID may come from a model, or from a
/// chat which somebody imported, and must never lead out of the folder of the results.
/// </remarks>
public static class CalculationResultId
{
    private const char PREFIX = 'r';

    /// <summary>
    /// The ID of the result with a number.
    /// </summary>
    /// <param name="number">The number, from 1.</param>
    /// <returns>The ID.</returns>
    public static string Of(ulong number) => string.Create(CultureInfo.InvariantCulture, $"{PREFIX}{number}");

    /// <summary>
    /// Reads the number out of an ID.
    /// </summary>
    /// <param name="id">The ID.</param>
    /// <param name="number">The number.</param>
    /// <returns>False when the text is no ID of a result.</returns>
    public static bool TryGetNumber(string? id, out ulong number)
    {
        number = 0;
        return id is [PREFIX, >= '1' and <= '9', ..] && ulong.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }
}