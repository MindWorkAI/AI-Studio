using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// An eigenvalue as MatrixSpectrum knows it, or several of them which are the roots of the same polynomial.
/// </summary>
/// <param name="Factor">The factor of the characteristic polynomial it is a root of, with its multiplicity.</param>
/// <param name="Value">The eigenvalue; null when only the polynomial says what it is.</param>
/// <param name="Expression">The eigenvalue as an expression, or else the polynomial, whose roots all of these eigenvalues are.</param>
/// <param name="FactorAsMonic">The factor as an expression, divided by the coefficient of its highest power.</param>
public sealed record ExactEigenvalue(PolynomialFactor Factor, ExactFraction? Value, Entity Expression, Entity FactorAsMonic);