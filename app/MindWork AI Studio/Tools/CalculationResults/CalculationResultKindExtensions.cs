namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Reads the names under which chats and files keep the kinds of calculation results.
/// </summary>
internal static class CalculationResultKindExtensions
{
    private static readonly Dictionary<string, CalculationResultKind> KINDS = Enum.GetValues<CalculationResultKind>().ToDictionary(kind => kind.ToString(), StringComparer.OrdinalIgnoreCase);

    extension(CalculationResultKind)
    {
        /// <summary>
        /// The kind with a name; UNKNOWN for one which this version of AI Studio does not know, and NONE without a name.
        /// </summary>
        /// <param name="name">The name, in upper or lower case.</param>
        public static CalculationResultKind FromName(string? name) => string.IsNullOrEmpty(name)
            ? CalculationResultKind.NONE
            : KINDS.GetValueOrDefault(name, CalculationResultKind.UNKNOWN);
    }
}