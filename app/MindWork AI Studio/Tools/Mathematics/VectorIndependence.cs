using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Why some eigenvectors are independent, see Eigenspace.
/// </summary>
/// <param name="Verification">How far it was checked.</param>
/// <param name="NonZeroValue">What must not be 0, so that it holds.</param>
public sealed record VectorIndependence(SymbolicVerification Verification, ExactPolynomial NonZeroValue);