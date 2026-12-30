using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Mathematics;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// What linear_algebra says about eigenvalues, and which of their eigenvectors belong into a file.
/// </summary>
/// <remarks>
/// All eigenvectors of eigenvalues which are written out are the columns of a single stored matrix, in the order of the answer: when the
/// matrix is diagonalizable, a model can go on with the inverse of this matrix. The eigenvectors which belong to the roots of a polynomial
/// are a result of their own, which holds only where the variable of the polynomial is such a root.
/// </remarks>
/// <param name="eigenvalues">The eigenvalues, with their eigenvectors when the model asked for them.</param>
/// <param name="digits">How many significant digits every decimal has for certain.</param>
internal sealed class EigenvalueAnswer(IReadOnlyList<Eigenvalue> eigenvalues, int digits)
{
    /// <summary>
    /// Whether the model would read too many entries with all of their digits. An eigenvector of a polynomial counts once for each root it has decimals for.
    /// </summary>
    private readonly bool hasManyEntries = eigenvalues.Sum(eigenvalue => eigenvalue.Vectors?.Sum(vector => vector.Entries.Count * Math.Max(1, vector.Decimals.Count)) ?? 0) > MathLimits.MAX_ENTRIES_SHOWN_IN_FULL;

    /// <summary>
    /// The positions of the eigenvalues whose exact eigenvectors are not too long for the answer, beginning with the shortest ones.
    /// </summary>
    private readonly HashSet<int> shortEnough = FindShortEnough(eigenvalues);

    /// <summary>
    /// The positions of the eigenvalues whose eigenvectors are stored together.
    /// </summary>
    private readonly IReadOnlyList<int[]> groups = GroupsOf(eigenvalues);

    /// <summary>
    /// What is stored; empty when a model can copy all of the eigenvectors.
    /// </summary>
    /// <param name="condition">Where the result holds; null when it holds everywhere, or when nothing is known about it.</param>
    /// <returns>The eigenvectors which are written out, if there are any, and those of each polynomial.</returns>
    /// <exception cref="MathComputationException">The condition of a part is too long.</exception>
    public IReadOnlyList<StorablePart> CreateParts(string? condition) => this.hasManyEntries || this.shortEnough.Count < eigenvalues.Count ? [..this.groups.Select(positions => this.PartOf(positions, condition))] : [];

    /// <summary>
    /// Adds the eigenvalues to an answer, with the IDs of their stored eigenvectors.
    /// </summary>
    /// <param name="json">The answer.</param>
    /// <param name="stored">The references of the parts, in their order, null for each which nobody stored; empty when nothing was stored at all.</param>
    /// <param name="issues">What the model has to know, to add to.</param>
    /// <returns>Whether the answer has decimals now which have all of their digits.</returns>
    public bool AddTo(JsonObject json, IReadOnlyList<StoredCalculationResult?> stored, List<string> issues)
    {
        var storedByPosition = this.groups.Zip(stored).SelectMany(pair => pair.First.Select(position => KeyValuePair.Create(position, pair.Second))).ToDictionary();
        if (!eigenvalues[this.groups[0][0]].IsRootOf && storedByPosition.GetValueOrDefault(this.groups[0][0]) is { } matrix)
            json["stored_result"] = matrix.Id;

        var described = new JsonArray();
        var leftOut = new List<int>();
        var hasRounded = false;
        var hasFull = eigenvalues.Any(eigenvalue => eigenvalue.Decimals.Count > 0);
        foreach (var (position, eigenvalue) in eigenvalues.Index())
        {
            var entry = Describe(eigenvalue);
            described.Add((JsonNode)entry);
            if (eigenvalue.Vectors is not { } vectors)
                continue;

            var reference = storedByPosition.GetValueOrDefault(position);
            if (eigenvalue.IsRootOf && reference is not null)
                entry["stored_result"] = reference.Id;

            var hasDecimals = vectors.All(vector => vector.Decimals.Count > 0);
            var saysAll = vectors.All(vector => vector.HasWholeNumbersOnly) && this.shortEnough.Contains(position);
            var isRounded = reference is not null && this.hasManyEntries && hasDecimals && !saysAll;
            hasRounded |= isRounded;
            hasFull |= hasDecimals && !saysAll && !isRounded;
            if (!isRounded && this.shortEnough.Contains(position))
                entry["eigenvectors"] = new JsonArray([..vectors.Select(vector => ArrayOf(vector.Entries))]);
            else if (!isRounded)
                leftOut.Add(position + 1);

            if (hasDecimals && !saysAll)
                entry["eigenvector_decimals"] = new JsonArray([..vectors.Select(vector => DecimalsOf(isRounded ? vector.RoundedDecimals : vector.Decimals, eigenvalue.IsRootOf))]);
        }

        json["eigenvalues"] = described;
        if (hasRounded)
            json["eigenvector_digits"] = MathLimits.ROUNDED_DIGITS;

        if (leftOut.Count > 0)
            issues.Add(string.Create(CultureInfo.InvariantCulture, $"'eigenvectors' is left out for eigenvalue {string.Join(", ", leftOut)}, since the exact eigenvectors have more than {MathLimits.MAX_RESULT_LENGTH:N0} characters together."));

        return hasFull;
    }

    private static JsonObject Describe(Eigenvalue eigenvalue)
    {
        var json = new JsonObject { [eigenvalue.IsRootOf ? "root_of" : "value"] = eigenvalue.Text };
        if (eigenvalue.Latex != eigenvalue.Text)
            json[eigenvalue.IsRootOf ? "root_of_latex" : "latex"] = eigenvalue.Latex;

        if (eigenvalue.Decimals.Count > 0)
            json[eigenvalue.IsRootOf ? "decimals" : "decimal"] = eigenvalue.IsRootOf ? ArrayOf(eigenvalue.Decimals) : eigenvalue.Decimals[0];

        json["multiplicity"] = eigenvalue.Multiplicity;
        return json;
    }

    private static JsonArray DecimalsOf(IReadOnlyList<IReadOnlyList<string>> decimals, bool isRootOf) => isRootOf ? new([..decimals.Select(ArrayOf)]) : ArrayOf(decimals[0]);

    private static JsonArray ArrayOf(IEnumerable<string> texts) => new([..texts.Select(text => JsonValue.Create(text))]);

    private static HashSet<int> FindShortEnough(IReadOnlyList<Eigenvalue> eigenvalues)
    {
        var found = new HashSet<int>();
        var total = 0L;
        foreach (var (position, eigenvalue) in eigenvalues.Index().OrderBy(pair => LengthOf(pair.Item)))
        {
            total += LengthOf(eigenvalue);
            if (total <= MathLimits.MAX_RESULT_LENGTH)
                found.Add(position);
        }

        return found;

        static long LengthOf(Eigenvalue eigenvalue) => eigenvalue.Vectors?.Sum(vector => vector.Entries.Sum(entry => (long)entry.Length)) ?? 0;
    }

    private static IReadOnlyList<int[]> GroupsOf(IReadOnlyList<Eigenvalue> eigenvalues)
    {
        int[] values = [..Enumerable.Range(0, eigenvalues.Count).Where(position => !eigenvalues[position].IsRootOf)];
        var polynomials = Enumerable.Range(0, eigenvalues.Count).Except(values).Select(position => new[] { position });
        return values.Length == 0 ? [..polynomials] : [values, ..polynomials];
    }

    private StorablePart PartOf(int[] positions, string? condition)
    {
        var first = eigenvalues[positions[0]];
        Eigenvector[] vectors = [..positions.SelectMany(position => eigenvalues[position].Vectors!)];
        var rows = Enumerable.Range(0, vectors[0].Entries.Count).ToList();
        var hasDecimals = !first.IsRootOf && vectors.All(vector => vector.Decimals.Count > 0);
        var name = first.IsRootOf ? $"eigenvectors of eigenvalue {positions[0] + 1}" : "eigenvectors";
        return new(
            name,
            $"The {name}{(first.IsRootOf ? string.Empty : " with a value")} could not be stored, so no ID names them.",
            vectors.Length == 1 ? CalculationResultKind.VECTOR : CalculationResultKind.MATRIX,
            [..rows.SelectMany(row => vectors.Select(vector => vector.Entries[row]))],
            vectors.Length,
            hasDecimals ? [..rows.SelectMany(row => vectors.Select(vector => vector.Decimals[0][row]))] : [],
            digits,
            first.IsRootOf ? LinearAlgebraAnswer.CombineConditions([condition, $"{first.Text} = 0"]) : condition);
    }
}