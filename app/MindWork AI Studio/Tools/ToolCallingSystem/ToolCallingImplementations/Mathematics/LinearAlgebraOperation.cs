namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// What linear_algebra does with vectors and matrices, see LinearAlgebraOperationExtensions for what each operation takes.
/// </summary>
public enum LinearAlgebraOperation
{
    ADD_VECTORS = 0,
    SUBTRACT_VECTORS,
    SCALE_VECTOR,
    LINEAR_COMBINATION,
    DOT,
    CROSS,
    NORM,
    NORMALIZE,
    DISTANCE,
    ANGLE,
    PROJECT,

    ADD_MATRICES,
    SUBTRACT_MATRICES,
    SCALE_MATRIX,
    MULTIPLY_MATRICES,
    MULTIPLY_MATRIX_BY_VECTOR,
    TRANSPOSE,
    TRACE,
    POWER,
    DETERMINANT,
    INVERSE,
    RREF,
    RANK,
    NULL_SPACE,
    SOLVE_LINEAR_SYSTEM,

    CHARACTERISTIC_POLYNOMIAL,
    EIGENVALUES,
    EIGENVECTORS,

    SINGULAR_VALUE_DECOMPOSITION,
    CONDITION_NUMBER,
    LEAST_SQUARES,
}