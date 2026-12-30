namespace AIStudio.Tools.Rust;

/// <summary>
/// The eigenvalues of a matrix as floating-point numbers, each as often as it occurs, beginning with the smallest real part.
/// </summary>
/// <param name="Real">The real parts of the eigenvalues.</param>
/// <param name="Imaginary">Their imaginary parts.</param>
/// <param name="Errors">How far each eigenvalue is from the true one at most, or null when nobody can tell.</param>
/// <param name="Groups">The positions of the eigenvalues which cannot be told apart, since they differ by no more than their errors. An eigenvalue which differs from all others is in no group.</param>
/// <param name="Vectors">The eigenvectors as columns, in the order of the eigenvalues, each with a length of 1; null when nobody asked for them. Those of a group only span a space together.</param>
/// <param name="VectorErrors">How long the difference between each eigenvector and the true one is at most, or null when nobody can tell, as within a group.</param>
public sealed record NumericalEigenvalues(IReadOnlyList<double> Real, IReadOnlyList<double> Imaginary, IReadOnlyList<double?> Errors, IReadOnlyList<IReadOnlyList<int>> Groups, NumericalMatrix? Vectors, IReadOnlyList<double?> VectorErrors);