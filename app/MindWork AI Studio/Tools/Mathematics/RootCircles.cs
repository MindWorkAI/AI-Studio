namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Circles around the roots of a polynomial, each of which holds exactly one of them.
/// </summary>
/// <param name="Precision">Which of the precisions of PolynomialRootFinder they were found with.</param>
/// <param name="Centers">The centers of the circles.</param>
/// <param name="Radii">The sizes of their radii, see ComplexFloat; negative infinity for a center which is the root itself.</param>
public sealed record RootCircles(int Precision, IReadOnlyList<ComplexFloat> Centers, IReadOnlyList<double> Radii);