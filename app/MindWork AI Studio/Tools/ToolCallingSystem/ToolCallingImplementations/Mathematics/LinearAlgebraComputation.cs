using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Carries out a call of linear_algebra, whose arguments LinearAlgebraArguments read.
/// </summary>
/// <remarks>
/// Call it inside a computation of MathComputationService.
/// </remarks>
internal static class LinearAlgebraComputation
{
    /// <summary>
    /// Carries out the operation.
    /// </summary>
    /// <param name="request">The computation, with the entries of the stored results it names.</param>
    /// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    /// <returns>What the model gets to know, before the result is stored.</returns>
    /// <exception cref="MathComputationException">An entry cannot be read, or nothing can be computed with it.</exception>
    public static LinearAlgebraAnswer Compute(LinearAlgebraRequest request, ILogger logger, CancellationToken token)
    {
        var operationName = LinearAlgebraArguments.NameOf(request.Operation);
        IReadOnlyList<Entity>[] vectors = [..request.Vectors.Select((vector, number) => (IReadOnlyList<Entity>)[..vector.Entries.Select((entry, index) => EntryReader.Read(entry, $"{LinearAlgebraArguments.VECTORS}, entry {index + 1} of vector {number + 1}"))])];
        Entity[] coefficients = [..request.Coefficients.Select((coefficient, index) => EntryReader.Read(coefficient, $"{LinearAlgebraArguments.COEFFICIENTS}, entry {index + 1}"))];
        var question = new JsonObject
        {
            ["operation"] = operationName,
            ["vectors"] = new JsonArray([..vectors.Select((vector, number) => JsonValue.Create(request.Vectors[number].Stored?.Id ?? MathFormatting.ToText(MathS.Vector([..vector]), $"Vector {number + 1} as read")))]),
        };

        if (coefficients.Length > 0)
            question["coefficients"] = new JsonArray([..coefficients.Select(coefficient => JsonValue.Create(MathFormatting.ToText(coefficient, "A coefficient as read")))]);

        if (request.Operation is LinearAlgebraOperation.NORM or LinearAlgebraOperation.DISTANCE)
            question["norm_type"] = LinearAlgebraArguments.NameOf(request.Norm);

        var issues = new List<string>();
        var doubtfulValues = new DoubtfulValues();
        var realEntryTest = new RealEntryTest(doubtfulValues, logger, token);
        var domain = coefficients.All(realEntryTest.IsReal) && vectors.All(vector => vector.All(realEntryTest.IsReal)) ? Domain.Real : Domain.Complex;
        if (TakesRealEntriesOnly(request.Operation))
        {
            if (domain is Domain.Complex)
                throw RefuseComplexEntry(operationName, vectors, realEntryTest);

            if (vectors.Any(vector => vector.Any(MathVariables.HasAny)))
                issues.Add("The variables stand for real numbers.");
        }

        return new(operationName, question, Compute(request, new VectorAlgebra(domain, doubtfulValues, issues, logger, token), vectors, coefficients), [..request.Vectors.Select(vector => vector.Origin).OfType<StoredResultOrigin>().Distinct()], issues);
    }

    private static LinearAlgebraResult Compute(LinearAlgebraRequest request, VectorAlgebra algebra, IReadOnlyList<Entity>[] vectors, Entity[] coefficients) => request.Operation switch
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

    private static bool TakesRealEntriesOnly(LinearAlgebraOperation operation) => operation is LinearAlgebraOperation.DOT or LinearAlgebraOperation.NORM or LinearAlgebraOperation.NORMALIZE or LinearAlgebraOperation.DISTANCE or LinearAlgebraOperation.ANGLE or LinearAlgebraOperation.PROJECT;

    private static MathComputationException RefuseComplexEntry(string operationName, IReadOnlyList<Entity>[] vectors, RealEntryTest realEntryTest)
    {
        var number = Array.FindIndex(vectors, vector => !vector.All(realEntryTest.IsReal));
        var index = vectors[number].TakeWhile(realEntryTest.IsReal).Count();
        return new($"Entry {index + 1} of vector {number + 1} is '{MathFormatting.ToText(vectors[number][index], "An entry as read")}', which is not real, but the operation '{operationName}' takes real numbers only. For complex ones, a dot product is defined in two ways, with and without conjugation, and lengths, distances, angles, and projections depend on it.");
    }
}