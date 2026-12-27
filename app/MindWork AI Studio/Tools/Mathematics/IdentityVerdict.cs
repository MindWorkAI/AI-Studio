namespace AIStudio.Tools.Mathematics;

/// <summary>
/// What is known about the equality of two expressions.
/// </summary>
public enum IdentityVerdict
{
    /// <summary>
    /// The equality is neither proved nor refuted.
    /// </summary>
    UNDECIDED = 0,

    /// <summary>
    /// The expressions are equal wherever both have a value.
    /// </summary>
    PROVED,

    /// <summary>
    /// The expressions are equal, by rules which hold only under conditions nobody checked.
    /// </summary>
    PROVED_UNDER_CONDITIONS,

    /// <summary>
    /// The expressions differ at a point where both have a value.
    /// </summary>
    REFUTED,
}