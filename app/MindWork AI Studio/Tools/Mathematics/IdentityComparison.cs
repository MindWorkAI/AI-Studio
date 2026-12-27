namespace AIStudio.Tools.Mathematics;

/// <summary>
/// What the values of two expressions at the points of IdentityPoints say about their equality.
/// </summary>
/// <param name="Outcome">Whether the values agree; not possible when too few points have one.</param>
/// <param name="Counterexample">Where they differ, for a failed comparison only.</param>
public sealed record IdentityComparison(NumericCheckOutcome Outcome, IdentityCounterexample? Counterexample = null);