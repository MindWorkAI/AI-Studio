using System.Globalization;

using AngouriMath;

namespace AIStudio.Tools.Mathematics;

/// <summary>
/// Turns eigenvectors into texts with their decimals.
/// </summary>
/// <remarks>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="workspace">What the call computes with.</param>
/// <param name="issues">The issues of the result.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class EigenvectorWriter(MatrixWorkspace workspace, List<string> issues, CancellationToken token)
{
    /// <summary>
    /// How many significant digits all decimals have for certain.
    /// </summary>
    public int Digits { get; private set; } = ResultDecimals.DIGITS;

    /// <summary>
    /// Writes the eigenvectors of all eigenvalues.
    /// </summary>
    /// <param name="spaces">The eigenvectors of each eigenvalue.</param>
    /// <param name="roots">The numbers of each eigenvalue which is a root of a polynomial; null for any other, and for one without numbers.</param>
    /// <returns>The eigenvectors of each eigenvalue, in the same order.</returns>
    /// <exception cref="MathComputationException">The eigenvectors are too long.</exception>
    public IReadOnlyList<IReadOnlyList<Eigenvector>> Write(IReadOnlyList<Eigenspace> spaces, IReadOnlyList<CertainRoots?> roots)
    {
        Entity[][][] vectors = [..spaces.Select(ColumnsOf)];
        string[][][] texts = [..vectors.Select((space, index) => space.Select((entries, number) => entries.Select((entry, row) => MathFormatting.ToText(entry, NameOf(index, number, row))).ToArray()).ToArray())];
        var length = texts.Sum(space => space.Sum(entries => entries.Sum(entry => (long)entry.Length)));
        if (length > MathLimits.MAX_MATRIX_RESULT_LENGTH)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The entries of the eigenvectors have {length:N0} characters together, but at most {MathLimits.MAX_MATRIX_RESULT_LENGTH:N0} are returned."));

        var decimals = this.DecimalsOfValues(spaces, vectors);
        return
        [
            ..vectors.Select((space, index) => spaces[index].Eigenvalue.Value is null
                ? this.AtRoots(spaces[index], texts[index], roots[index], index + 1)
                : [..space.Select((entries, number) => new Eigenvector(texts[index][number], ListOf(decimals[index][number]?.Texts), ListOf(decimals[index][number]?.RoundedTexts), !entries.Any(MathVariables.HasAny) && !entries.Any(ResultDecimals.TellsMoreThan)))])
        ];
    }

    /// <summary>
    /// The decimals of all eigenvectors which are written out and have no variables; null for any other. The first index is that of the eigenvalue.
    /// </summary>
    private DecimalTexts?[][] DecimalsOfValues(IReadOnlyList<Eigenspace> spaces, Entity[][][] vectors)
    {
        DecimalTexts?[][] all = [..vectors.Select(space => new DecimalTexts?[space.Length])];
        var positions = new List<KeyValuePair<int, int>>();
        for (var index = 0; index < vectors.Length; index++)
            for (var number = 0; number < vectors[index].Length; number++)
                if (spaces[index].Eigenvalue.Value is not null && !vectors[index][number].Any(MathVariables.HasAny))
                    positions.Add(new(index, number));

        if (positions.Count == 0)
            return all;

        var size = vectors[0][0].Length;
        var decimals = workspace.Writer.DecimalsOf([..positions.SelectMany(position => vectors[position.Key][position.Value])], entry => NameOf(positions[entry / size].Key, positions[entry / size].Value, entry % size));
        if (decimals.Texts.Count == 0)
            return all;

        this.Digits = Math.Min(this.Digits, decimals.Digits);
        foreach (var (index, position) in positions.Index())
            all[position.Key][position.Value] = new([..decimals.Texts.Skip(index * size).Take(size)], [..decimals.RoundedTexts.Skip(index * size).Take(size)], decimals.Digits);

        return all;
    }

    /// <summary>
    /// The eigenvectors whose entries hold for each root of a polynomial, with their decimals at these roots: those of all eigenvectors, or none at all.
    /// </summary>
    private IReadOnlyList<Eigenvector> AtRoots(Eigenspace space, string[][] texts, CertainRoots? roots, int number)
    {
        IReadOnlyList<Eigenvector> withoutDecimals = [..texts.Select(entries => new Eigenvector(entries, [], [], false))];
        if (roots is null)
            return withoutDecimals;

        var found = new List<Eigenvector>();
        foreach (var (column, entries) in texts.Index())
        {
            var values = new List<IReadOnlyList<Entity.Number.Complex>>();
            for (var row = 0; row < space.Vectors.RowCount; row++)
            {
                token.ThrowIfCancellationRequested();
                if (roots.ValuesOf(space.Vectors.Exact[row, column]) is not { } atRoots)
                {
                    issues.Add($"Eigenvalue {number}: the terms of an entry of its eigenvectors nearly cancel at a root, so the digits stay uncertain, and there are no decimals for these eigenvectors.");
                    return withoutDecimals;
                }

                values.Add(atRoots);
            }

            found.Add(new(entries, Format(values, ResultDecimals.DIGITS), Format(values, MathLimits.ROUNDED_DIGITS), false));
        }

        return found;

        IReadOnlyList<IReadOnlyList<string>> Format(List<IReadOnlyList<Entity.Number.Complex>> values, int digits) => [..Enumerable.Range(0, roots.Numbers.Count).Select(root => (IReadOnlyList<string>)[..values.Select(entry => MathFormatting.FormatNumber(entry[root], digits))])];
    }

    private static IReadOnlyList<IReadOnlyList<string>> ListOf(IReadOnlyList<string>? texts) => texts is null ? [] : [texts];

    private static Entity[][] ColumnsOf(Eigenspace space) => [..Enumerable.Range(0, space.Dimension).Select(column => Enumerable.Range(0, space.Vectors.RowCount).Select(row => space.Vectors[row, column]).ToArray())];

    private static string NameOf(int index, int column, int row) => $"Entry {row + 1} of eigenvector {column + 1} of eigenvalue {index + 1}";
}