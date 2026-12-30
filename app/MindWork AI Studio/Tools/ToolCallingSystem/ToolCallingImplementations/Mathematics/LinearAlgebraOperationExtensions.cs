namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// What each operation of linear_algebra takes.
/// </summary>
internal static class LinearAlgebraOperationExtensions
{
    /// <param name="operation">The operation.</param>
    extension(LinearAlgebraOperation operation)
    {
        /// <summary>
        /// Whether the operation computes with a matrix. All others compute with vectors only.
        /// </summary>
        public bool TakesMatrix => operation is LinearAlgebraOperation.SCALE_MATRIX or LinearAlgebraOperation.TRANSPOSE or LinearAlgebraOperation.RREF or LinearAlgebraOperation.RANK or LinearAlgebraOperation.NULL_SPACE
            || operation.TakesSecondMatrix || operation.TakesSquareMatrix || operation.TakesMatrixAndVector;

        /// <summary>
        /// Whether the operation computes with two matrices.
        /// </summary>
        public bool TakesSecondMatrix => operation is LinearAlgebraOperation.ADD_MATRICES or LinearAlgebraOperation.SUBTRACT_MATRICES or LinearAlgebraOperation.MULTIPLY_MATRICES;

        /// <summary>
        /// Whether the operation has a meaning only for a matrix with as many rows as columns.
        /// </summary>
        public bool TakesSquareMatrix => operation is LinearAlgebraOperation.TRACE or LinearAlgebraOperation.POWER or LinearAlgebraOperation.DETERMINANT or LinearAlgebraOperation.INVERSE || operation.FindsEigenvalues;

        /// <summary>
        /// Whether the operation is about the eigenvalues or eigenvectors of a matrix, see EigenAlgebra.
        /// </summary>
        public bool FindsEigenvalues => operation is LinearAlgebraOperation.CHARACTERISTIC_POLYNOMIAL or LinearAlgebraOperation.EIGENVALUES or LinearAlgebraOperation.EIGENVECTORS;

        /// <summary>
        /// Whether the tool computes the operation with floating-point numbers when the matrix is too large for an exact computation, see NumericalLinearAlgebra.
        /// </summary>
        public bool HasNumericalForm => operation is LinearAlgebraOperation.EIGENVALUES or LinearAlgebraOperation.EIGENVECTORS;

        /// <summary>
        /// Whether the operation computes with a matrix and a single vector.
        /// </summary>
        public bool TakesMatrixAndVector => operation is LinearAlgebraOperation.MULTIPLY_MATRIX_BY_VECTOR or LinearAlgebraOperation.SOLVE_LINEAR_SYSTEM;

        /// <summary>
        /// Whether the operation multiplies by numbers which the model names.
        /// </summary>
        public bool TakesCoefficients => operation is LinearAlgebraOperation.SCALE_VECTOR or LinearAlgebraOperation.LINEAR_COMBINATION or LinearAlgebraOperation.SCALE_MATRIX;

        /// <summary>
        /// Whether the operation measures a length in a way the model may choose.
        /// </summary>
        public bool TakesNorm => operation is LinearAlgebraOperation.NORM or LinearAlgebraOperation.DISTANCE;

        /// <summary>
        /// Whether complex entries would leave open what the result is, since a dot product is defined in two ways for them.
        /// </summary>
        public bool TakesRealEntriesOnly => operation is LinearAlgebraOperation.DOT or LinearAlgebraOperation.NORM or LinearAlgebraOperation.NORMALIZE or LinearAlgebraOperation.DISTANCE or LinearAlgebraOperation.ANGLE or LinearAlgebraOperation.PROJECT;
    }
}