using System.Globalization;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Lists the values of a numerical result which an issue is about, counted from 1.
/// </summary>
internal static class NumericalPositions
{
    /// <summary>
    /// How many positions or groups an issue names, so that a large matrix does not fill the context of the model with them.
    /// </summary>
    private const int MAX_NAMED = 10;

    /// <summary>
    /// Names the values, e.g., eigenvalue 3, or eigenvalues 1, 2, 5.
    /// </summary>
    /// <param name="name">What a single value is called, e.g., eigenvalue.</param>
    /// <param name="positions">Their positions, counted from 0.</param>
    public static string Name(string name, IReadOnlyCollection<int> positions) => $"{name}{(positions.Count is 1 ? string.Empty : "s")} {List([..positions.Select(position => Text(position + 1))], ", ")}";

    /// <summary>
    /// Lists groups of values, e.g., 1, 2; 4, 5, 6.
    /// </summary>
    /// <param name="groups">The positions of each group, counted from 0.</param>
    public static string ListGroups(IEnumerable<IReadOnlyList<int>> groups) => List([..groups.Select(group => List([..group.Select(position => Text(position + 1))], ", "))], "; ");

    private static string List(IReadOnlyList<string> texts, string separator) => texts.Count <= MAX_NAMED
        ? string.Join(separator, texts)
        : $"{string.Join(separator, texts.Take(MAX_NAMED))}{separator}and {Text(texts.Count - MAX_NAMED)} more";

    private static string Text(int number) => number.ToString("N0", CultureInfo.InvariantCulture);
}