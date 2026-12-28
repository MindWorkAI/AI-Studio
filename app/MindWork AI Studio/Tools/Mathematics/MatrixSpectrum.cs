using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// All eigenvalues of a matrix, and where they come from.
/// </summary>
/// <param name="Matrix">The matrix.</param>
/// <param name="Shifted">The matrix minus the variable times the identity matrix.</param>
/// <param name="Variable">The variable of the polynomials.</param>
/// <param name="Unknown">The position of the variable in the ring.</param>
/// <param name="Blocks">The rows of each block on the diagonal, see BlockStructure.</param>
/// <param name="BlockPolynomials">The characteristic polynomial of each block. Their product is that of the matrix.</param>
/// <param name="Eigenvalues">The eigenvalues, each of them once.</param>
public sealed record MatrixSpectrum(MatrixOperand Matrix, MatrixOperand Shifted, Entity.Variable Variable, int Unknown, IReadOnlyList<int[]> Blocks, IReadOnlyList<Entity> BlockPolynomials, IReadOnlyList<ExactEigenvalue> Eigenvalues);