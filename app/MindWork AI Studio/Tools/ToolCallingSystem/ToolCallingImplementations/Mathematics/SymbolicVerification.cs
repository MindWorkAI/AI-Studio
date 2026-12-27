namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// How far the tool could check a result of its own.
/// </summary>
public enum SymbolicVerification
{
    /// <summary>
    /// The result could not be checked, e.g., since it has no value at too many sample points.
    /// </summary>
    NOT_POSSIBLE = 0,

    /// <summary>
    /// The result agrees with a numeric check, which supports it without proving it.
    /// </summary>
    PASSED,

    /// <summary>
    /// The result is proved for all real numbers for which it has a value.
    /// </summary>
    PROVED,

    /// <summary>
    /// The result is wrong somewhere, or always.
    /// </summary>
    FAILED,
}