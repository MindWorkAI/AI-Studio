namespace AIStudio.Tools.Mathematics;

/// <summary>
/// The answer to the question whether two expressions are equal.
/// </summary>
/// <param name="Verdict">What is known about the equality.</param>
/// <param name="Counterexample">Where the expressions differ, for a refuted equality only.</param>
/// <param name="IsNumericallyEqual">Whether an undecided equality holds at every point it was checked at, which supports it without proving it.</param>
public sealed record IdentityProof(IdentityVerdict Verdict, IdentityCounterexample? Counterexample = null, bool IsNumericallyEqual = false)
{
    /// <summary>
    /// The equality is neither proved nor refuted.
    /// </summary>
    public static readonly IdentityProof UNDECIDED = new(IdentityVerdict.UNDECIDED);

    /// <summary>
    /// The expressions are equal wherever both have a value.
    /// </summary>
    public static readonly IdentityProof PROVED = new(IdentityVerdict.PROVED);

    /// <summary>
    /// The expressions are equal, by rules which hold only under conditions nobody checked.
    /// </summary>
    public static readonly IdentityProof PROVED_UNDER_CONDITIONS = new(IdentityVerdict.PROVED_UNDER_CONDITIONS);
}