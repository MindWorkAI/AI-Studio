namespace AIStudio.AIOperations;

/// <summary>
/// Reads the names of members of enumerations, as models write them in their answers.
/// </summary>
/// <remarks>
/// The answer types of the AI operations keep such names as text, see AIOperationsJson.OPTIONS, so that a check can
/// say which word the model got wrong instead of failing on the first unknown one.
/// </remarks>
internal static class ModelAnswerNames
{
    /// <summary>
    /// Reads the name of a member of an enumeration: in any case, with spaces or hyphens for underscores.
    /// </summary>
    /// <typeparam name="T">The enumeration.</typeparam>
    /// <param name="text">The name, as the model wrote it; null when it wrote none.</param>
    /// <param name="value">The member; its default when the text names none.</param>
    /// <returns>Whether the text names a member.</returns>
    public static bool TryRead<T>(string? text, out T value) where T : struct, Enum
    {
        value = default;
        var name = text?.Trim().Replace(' ', '_').Replace('-', '_');
        var match = Enum.GetNames<T>().FirstOrDefault(candidate => string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase));
        if (match is null)
            return false;

        value = Enum.Parse<T>(match);
        return true;
    }
}