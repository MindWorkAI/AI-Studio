namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Why a stored calculation result cannot be used.
/// </summary>
public enum CalculationResultIssue
{
    /// <summary>
    /// Its file is gone.
    /// </summary>
    MISSING,

    /// <summary>
    /// Its file cannot be read, is too large, or does not hold what AI Studio wrote.
    /// </summary>
    UNREADABLE,

    /// <summary>
    /// A newer version of AI Studio wrote it, in a newer format or as a kind which this version does not know.
    /// </summary>
    FROM_NEWER_VERSION,
}