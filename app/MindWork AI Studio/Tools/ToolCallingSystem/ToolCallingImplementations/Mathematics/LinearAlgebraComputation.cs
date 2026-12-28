using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Carries out a call of linear_algebra, whose arguments LinearAlgebraArguments read.
/// </summary>
/// <remarks>
/// Make one for each call, and use it inside a computation of MathComputationService: VectorAlgebra, MatrixAlgebra,
/// LinearSystemAlgebra, and EigenAlgebra share its limits.
/// </remarks>
/// <param name="request">The computation, with the entries of the stored results it names.</param>
/// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
/// <param name="token">The cancellation token of the computation.</param>
internal sealed class LinearAlgebraComputation(LinearAlgebraRequest request, ILogger logger, CancellationToken token)
{
    private readonly string operationName = LinearAlgebraArguments.NameOf(request.Operation);

    private readonly List<string> issues = [];

    private readonly DoubtfulValues doubtfulValues = new();

    /// <summary>
    /// Carries out the operation.
    /// </summary>
    /// <returns>What the model gets to know, before the result is stored.</returns>
    /// <exception cref="MathComputationException">An entry cannot be read, or nothing can be computed with it.</exception>
    public LinearAlgebraAnswer Compute()
    {
        IReadOnlyList<Entity>[][] matrices = [..request.Matrices.Select((matrix, number) => Read(matrix, number == 0 ? LinearAlgebraArguments.MATRIX : LinearAlgebraArguments.SECOND_MATRIX))];
        IReadOnlyList<Entity>[] vectors = [..request.Vectors.Select((vector, number) => (IReadOnlyList<Entity>)[..vector.Entries.Select((entry, index) => EntryReader.Read(entry, $"{LinearAlgebraArguments.VECTORS}, entry {index + 1} of vector {number + 1}"))])];
        Entity[] coefficients = [..request.Coefficients.Select((coefficient, index) => EntryReader.Read(coefficient, $"{LinearAlgebraArguments.COEFFICIENTS}, entry {index + 1}"))];
        var question = this.DescribeQuestion(matrices, vectors, coefficients);

        var realEntryTest = new RealEntryTest(this.doubtfulValues, logger, token);
        var domain = coefficients.Concat(vectors.SelectMany(vector => vector)).Concat(matrices.SelectMany(rows => rows.SelectMany(row => row))).All(realEntryTest.IsReal) ? Domain.Real : Domain.Complex;
        if (request.Operation.TakesRealEntriesOnly)
        {
            if (domain is Domain.Complex)
                throw this.RefuseComplexEntry(vectors, realEntryTest);

            if (vectors.Any(vector => vector.Any(MathVariables.HasAny)))
                this.issues.Add("The variables stand for real numbers.");
        }

        var result = matrices.Length > 0
            ? this.ComputeWithMatrices(domain, matrices, vectors, coefficients)
            : this.ComputeWithVectors(new(domain, this.doubtfulValues, this.issues, logger, token), vectors, coefficients);

        return new(this.operationName, question, result, [..request.Origins], this.issues);
    }

    private static IReadOnlyList<Entity>[] Read(MatrixArgument matrix, string argument) =>
        [..matrix.Rows.Select((row, rowIndex) => (IReadOnlyList<Entity>)[..row.Select((entry, column) => EntryReader.Read(entry, $"{argument}, row {rowIndex + 1}, column {column + 1}"))])];

    /// <summary>
    /// Writes down the computation as the tool read it, so that the model notices an entry which means something else to the tool.
    /// </summary>
    private JsonObject DescribeQuestion(IReadOnlyList<Entity>[][] matrices, IReadOnlyList<Entity>[] vectors, Entity[] coefficients)
    {
        var question = new JsonObject { ["operation"] = this.operationName };
        for (var index = 0; index < matrices.Length; index++)
        {
            var stored = index == 0 ? request.Matrix?.Stored : request.SecondMatrix?.Stored;
            var text = stored?.Id ?? MathFormatting.ToListText(matrices[index].Select(row => MathFormatting.ToListText(row.Select(entry => MathFormatting.ToText(entry, "An entry as read")))));

            // The tool writes some entries longer than the model did, e.g., with spaces, which is no reason to refuse them:
            if (text.Length <= MathLimits.MAX_RESULT_LENGTH)
                question[index == 0 ? LinearAlgebraArguments.MATRIX : LinearAlgebraArguments.SECOND_MATRIX] = text;
        }

        if (request.Operation is LinearAlgebraOperation.POWER)
            question[LinearAlgebraArguments.EXPONENT] = request.Exponent;

        if (vectors.Length > 0)
            question[LinearAlgebraArguments.VECTORS] = new JsonArray([..vectors.Select((vector, number) => JsonValue.Create(request.Vectors[number].Stored?.Id ?? MathFormatting.ToText(MathS.Vector([..vector]), $"Vector {number + 1} as read")))]);

        if (coefficients.Length > 0)
            question[LinearAlgebraArguments.COEFFICIENTS] = new JsonArray([..coefficients.Select(coefficient => JsonValue.Create(MathFormatting.ToText(coefficient, "A coefficient as read")))]);

        if (request.Operation.TakesNorm)
            question[LinearAlgebraArguments.NORM_TYPE] = LinearAlgebraArguments.NameOf(request.Norm);

        return question;
    }

    private LinearAlgebraResult ComputeWithVectors(VectorAlgebra algebra, IReadOnlyList<Entity>[] vectors, Entity[] coefficients) => request.Operation switch
    {
        LinearAlgebraOperation.ADD_VECTORS => algebra.Add(vectors),
        LinearAlgebraOperation.SUBTRACT_VECTORS => algebra.Subtract(vectors[0], vectors[1]),
        LinearAlgebraOperation.SCALE_VECTOR or LinearAlgebraOperation.LINEAR_COMBINATION => algebra.Combine(coefficients, vectors),
        LinearAlgebraOperation.DOT => algebra.Dot(vectors[0], vectors[1]),
        LinearAlgebraOperation.CROSS => algebra.Cross(vectors[0], vectors[1]),
        LinearAlgebraOperation.NORM => algebra.Norm(vectors[0], request.Norm),
        LinearAlgebraOperation.NORMALIZE => algebra.Normalize(vectors[0]),
        LinearAlgebraOperation.DISTANCE => algebra.Distance(vectors[0], vectors[1], request.Norm),
        LinearAlgebraOperation.ANGLE => algebra.Angle(vectors[0], vectors[1]),
        _ => algebra.Project(vectors[0], vectors[1]),
    };

    private LinearAlgebraResult ComputeWithMatrices(Domain domain, IReadOnlyList<Entity>[][] matrices, IReadOnlyList<Entity>[] vectors, Entity[] coefficients)
    {
        var matrix = matrices[0];
        if (request.Operation is LinearAlgebraOperation.RREF or LinearAlgebraOperation.RANK or LinearAlgebraOperation.NULL_SPACE or LinearAlgebraOperation.SOLVE_LINEAR_SYSTEM)
        {
            var systems = new LinearSystemAlgebra(domain, this.doubtfulValues, this.issues, logger, token);
            return request.Operation switch
            {
                LinearAlgebraOperation.RREF => systems.EchelonForm(matrix),
                LinearAlgebraOperation.RANK => systems.Rank(matrix),
                LinearAlgebraOperation.NULL_SPACE => systems.NullSpace(matrix),
                _ => systems.Solve(matrix, vectors[0]),
            };
        }

        if (request.Operation.FindsEigenvalues)
        {
            var eigenAlgebra = new EigenAlgebra(domain, this.doubtfulValues, this.issues, logger, token);
            return request.Operation switch
            {
                LinearAlgebraOperation.EIGENVALUES => eigenAlgebra.Eigenvalues(matrix),
                LinearAlgebraOperation.EIGENVECTORS => eigenAlgebra.Eigenvectors(matrix),
                _ => eigenAlgebra.CharacteristicPolynomial(matrix),
            };
        }

        var algebra = new MatrixAlgebra(domain, this.doubtfulValues, this.issues, logger, token);
        return request.Operation switch
        {
            LinearAlgebraOperation.ADD_MATRICES => algebra.Add(matrix, matrices[1]),
            LinearAlgebraOperation.SUBTRACT_MATRICES => algebra.Subtract(matrix, matrices[1]),
            LinearAlgebraOperation.SCALE_MATRIX => algebra.Scale(matrix, coefficients[0]),
            LinearAlgebraOperation.MULTIPLY_MATRICES => algebra.Multiply(matrix, matrices[1]),
            LinearAlgebraOperation.MULTIPLY_MATRIX_BY_VECTOR => algebra.MultiplyByVector(matrix, vectors[0]),
            LinearAlgebraOperation.TRANSPOSE => algebra.Transpose(matrix),
            LinearAlgebraOperation.TRACE => algebra.Trace(matrix),
            LinearAlgebraOperation.POWER => algebra.Power(matrix, request.Exponent),
            LinearAlgebraOperation.DETERMINANT => algebra.Determinant(matrix),
            _ => algebra.Invert(matrix),
        };
    }

    private MathComputationException RefuseComplexEntry(IReadOnlyList<Entity>[] vectors, RealEntryTest realEntryTest)
    {
        var number = Array.FindIndex(vectors, vector => !vector.All(realEntryTest.IsReal));
        var index = vectors[number].TakeWhile(realEntryTest.IsReal).Count();
        return new($"Entry {index + 1} of vector {number + 1} is '{MathFormatting.ToText(vectors[number][index], "An entry as read")}', which is not real, but the operation '{this.operationName}' takes real numbers only. For complex ones, a dot product is defined in two ways, with and without conjugation, and lengths, distances, angles, and projections depend on it.");
    }
}