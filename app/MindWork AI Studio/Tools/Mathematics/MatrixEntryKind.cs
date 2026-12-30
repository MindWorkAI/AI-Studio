namespace AIStudio.Tools.Mathematics;

/// <summary>
/// What the entries of a matrix are, which decides how large it may be for an exact computation, see MatrixWorkspace.
/// </summary>
public enum MatrixEntryKind
{
    /// <summary>
    /// All of them are fractions.
    /// </summary>
    FRACTIONS = 0,

    /// <summary>
    /// None has a variable, but at least one has a root, i, or a value such as pi.
    /// </summary>
    ROOTS,

    /// <summary>
    /// At least one of them depends on a variable.
    /// </summary>
    VARIABLES,
}