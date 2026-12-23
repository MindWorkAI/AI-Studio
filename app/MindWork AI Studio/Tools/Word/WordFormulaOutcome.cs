namespace AIStudio.Tools.Word;

/// <summary>
/// How it went to turn the formulas of an export into Word formulas.
/// </summary>
internal enum WordFormulaOutcome
{
    /// <summary>
    /// Every formula which Pandoc knows is a Word formula now, or the export has no formulas at all.
    /// </summary>
    CONVERTED,

    /// <summary>
    /// All formulas stay LaTeX, because AI Studio found no Pandoc which it can use.
    /// </summary>
    NO_PANDOC,

    /// <summary>
    /// All formulas stay LaTeX, because Pandoc failed or took too long. The log tells why.
    /// </summary>
    FAILED,
}