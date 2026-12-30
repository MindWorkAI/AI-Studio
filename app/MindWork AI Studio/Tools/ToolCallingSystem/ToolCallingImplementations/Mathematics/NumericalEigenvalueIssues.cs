using AIStudio.Tools.Rust;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Says what is not certain about eigenvalues which were computed numerically.
/// </summary>
internal static class NumericalEigenvalueIssues
{
    /// <summary>
    /// Says what the model has to know.
    /// </summary>
    /// <param name="found">The eigenvalues.</param>
    /// <param name="values">The eigenvalues as the answer shows them.</param>
    /// <returns>The issues in whole sentences.</returns>
    public static IEnumerable<string> Describe(NumericalEigenvalues found, NumericalPart values)
    {
        int[] unknown = [..Enumerable.Range(0, found.Errors.Count).Where(position => found.Errors[position] is null)];
        if (unknown.Length > 0)
            yield return $"Nothing is certain about {NumericalPositions.Name("eigenvalue", unknown)}, so {(unknown.Length is 1 ? "its decimal is" : "their decimals are")} missing.";

        int[] zeros = [..values.ZeroPositions];
        if (zeros.Length > 0)
            yield return $"Not even the first digit of {NumericalPositions.Name("eigenvalue", zeros)} is certain, so {(zeros.Length is 1 ? "it stands" : "they stand")} as 0. The true value may be 0, or as small as the error.";

        if (found.Groups.Count > 0)
            yield return $"Some eigenvalues differ by no more than their errors, so each of these groups may be a single eigenvalue which occurs several times: {NumericalPositions.ListGroups(found.Groups)}.";

        if (found.Vectors is null)
            yield break;

        if (found.Groups.Count > 0)
            yield return "The eigenvectors of such a group are not certain one by one. Only the space which they span together is, and some of them can be nearly the same when there are fewer independent eigenvectors than eigenvalues.";

        var grouped = found.Groups.SelectMany(group => group).ToHashSet();
        int[] uncertain = [..Enumerable.Range(0, found.VectorErrors.Count).Where(position => found.VectorErrors[position] is null && !grouped.Contains(position))];
        if (uncertain.Length > 0)
            yield return $"No digit is certain in the eigenvector{(uncertain.Length is 1 ? string.Empty : "s")} of {NumericalPositions.Name("eigenvalue", uncertain)}: changing the entries of the matrix as little as rounding does leads to others.";
    }
}