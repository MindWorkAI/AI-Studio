using AIStudio.Tools.Rust;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Says in whole sentences what is not certain about a result which was computed numerically.
/// </summary>
internal static class NumericalIssues
{
    /// <summary>
    /// Says what the model has to know about eigenvalues.
    /// </summary>
    /// <param name="found">The eigenvalues.</param>
    /// <param name="values">The eigenvalues as the answer shows them.</param>
    public static IEnumerable<string> OfEigenvalues(NumericalEigenvalues found, NumericalPart values)
    {
        int[] unknown = [..Enumerable.Range(0, found.Errors.Count).Where(position => found.Errors[position] is null)];
        if (unknown.Length > 0)
            yield return $"Nothing is certain about {NumericalPositions.Name("eigenvalue", unknown)}, so {(unknown.Length is 1 ? "its decimal is" : "their decimals are")} missing.";

        foreach (var issue in OfZeros(values, "eigenvalue"))
            yield return issue;

        if (found.Groups.Count > 0)
            yield return $"Some eigenvalues differ by no more than their errors, so each of these groups may be a single eigenvalue which occurs several times: {NumericalPositions.ListGroups(found.Groups)}.";

        if (found.Vectors is null)
            yield break;

        if (found.Groups.Count > 0)
            yield return "The eigenvectors of such a group are not certain one by one. Only the space which they span together is, and some of them can be nearly the same when there are fewer independent eigenvectors than eigenvalues.";

        foreach (var issue in OfVectors(found.VectorErrors, found.Groups, "eigenvector", "eigenvalue"))
            yield return issue;
    }

    /// <summary>
    /// Says what the model has to know about a singular value decomposition.
    /// </summary>
    /// <param name="found">The singular values and vectors.</param>
    /// <param name="values">The singular values as the answer shows them.</param>
    public static IEnumerable<string> OfSingularValues(NumericalSingularValues found, NumericalPart values)
    {
        foreach (var issue in OfZeros(values, "singular value"))
            yield return issue;

        foreach (var issue in OfRank(found))
            yield return issue;

        if (found.Groups.Count > 0)
            yield return $"Some singular values differ by no more than their errors: {NumericalPositions.ListGroups(found.Groups)}. The singular vectors of such a group are not certain one by one. Only the space which they span together is.";

        foreach (var issue in OfVectors(found.VectorErrors, found.Groups, "singular vector", "singular value"))
            yield return issue;
    }

    /// <summary>
    /// Says what the model has to know about a rank which floating-point numbers cannot decide.
    /// </summary>
    /// <param name="found">The singular values.</param>
    public static IEnumerable<string> OfRank(NumericalSingularValues found)
    {
        // Only a matrix of zeros has singular values without any error:
        if (found.Rank < found.Values.Count && found.Error > 0)
            yield return "The rank counts the singular values which are larger than their error, so the true rank may be higher.";
    }

    /// <summary>
    /// Says which values stand as 0, since nobody knows a digit of them.
    /// </summary>
    /// <param name="values">The values as the answer shows them.</param>
    /// <param name="name">What a single value is called, e.g., eigenvalue.</param>
    public static IEnumerable<string> OfZeros(NumericalPart values, string name)
    {
        int[] zeros = [..values.ZeroPositions];
        if (zeros.Length > 0)
            yield return $"Not even the first digit of {NumericalPositions.Name(name, zeros)} is certain, so {(zeros.Length is 1 ? "it stands" : "they stand")} as 0. The true value may be 0, or as small as the error.";
    }

    /// <summary>
    /// Says which vectors have no certain digit for another reason than that their values cannot be told apart.
    /// </summary>
    private static IEnumerable<string> OfVectors(IReadOnlyList<double?> errors, IReadOnlyList<IReadOnlyList<int>> groups, string vectorName, string valueName)
    {
        var grouped = groups.SelectMany(group => group).ToHashSet();
        int[] uncertain = [..Enumerable.Range(0, errors.Count).Where(position => errors[position] is null && !grouped.Contains(position))];
        if (uncertain.Length > 0)
            yield return $"No digit is certain in the {vectorName}s of {NumericalPositions.Name(valueName, uncertain)}: changing the entries of the matrix as little as rounding does leads to others.";
    }
}