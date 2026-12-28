namespace AIStudio.Tools;

/// <summary>
/// Finds the values of an enumeration by the names under which stored data keeps them.
/// </summary>
/// <remarks>
/// For data which keeps the name itself, so that a name which only a newer version of AI Studio knows
/// survives until that version reads it again.
/// </remarks>
/// <typeparam name="TEnum">The enumeration.</typeparam>
internal static class EnumNames<TEnum> where TEnum : struct, Enum
{
    private static readonly Dictionary<string, TEnum> VALUES = Enum.GetValues<TEnum>().ToDictionary(value => value.ToString(), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Finds the value with a name.
    /// </summary>
    /// <param name="name">The name, in upper or lower case.</param>
    /// <returns>The value, or null when this version of AI Studio knows none with this name.</returns>
    public static TEnum? Find(string? name) => name is not null && VALUES.TryGetValue(name, out var value) ? value : null;
}