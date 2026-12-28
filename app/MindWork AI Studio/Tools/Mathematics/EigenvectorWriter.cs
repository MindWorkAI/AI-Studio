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
/// <param name="unknown">The position of the variable of the polynomials in the ring.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class EigenvectorWriter(MatrixWorkspace workspace, int unknown, CancellationToken token)
{
    /// <summary>
    /// How many significant digits all decimals have for certain.
    /// </summary>
    public int Digits { get; private set; } = ResultDecimals.DIGITS;

    /// <summary>
    /// Writes the eigenvectors of all eigenvalues.
    /// </summary>
    /// <param name="spaces">The eigenvectors of each eigenvalue.</param>
    /// <param name="roots">The numbers of each eigenvalue which is a root of a polynomial; none for any other, and without formulas for them.</param>
    /// <returns>The eigenvectors of each eigenvalue, in the same order.</returns>
    /// <exception cref="MathComputationException">The eigenvectors are too long.</exception>
    public IReadOnlyList<IReadOnlyList<Eigenvector>> Write(IReadOnlyList<Eigenspace> spaces, IReadOnlyList<IReadOnlyList<Entity.Number.Complex>> roots)
    {
        string[][][] texts = [..spaces.Select((space, index) => ColumnsOf(space).Select((column, number) => column.Select((entry, row) => MathFormatting.ToText(entry, NameOf(index, number, row))).ToArray()).ToArray())];
        var length = texts.Sum(space => space.Sum(vector => vector.Sum(entry => (long)entry.Length)));
        if (length > MathLimits.MAX_RESULT_LENGTH)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The entries of the eigenvectors have {length:N0} characters together, but at most {MathLimits.MAX_RESULT_LENGTH:N0} are returned."));

        var decimals = this.DecimalsOfValues(spaces);
        return [..texts.Select((space, index) => (IReadOnlyList<Eigenvector>)
        [
            ..space.Select((entries, number) => new Eigenvector(entries, spaces[index].Eigenvalue.Value is null
                ? [..roots[index].Select(root => this.DecimalsAt(spaces[index], number, root))]
                : decimals[index][number] is { } known ? [known] : []))
        ])];
    }

    /// <summary>
    /// The decimals of all eigenvectors which are written out and have more than whole numbers; null for any other. The first index is that of the eigenvalue.
    /// </summary>
    private IReadOnlyList<string>?[][] DecimalsOfValues(IReadOnlyList<Eigenspace> spaces)
    {
        IReadOnlyList<string>?[][] all = [..spaces.Select(space => new IReadOnlyList<string>?[space.Dimension])];
        var positions = new List<KeyValuePair<int, int>>();
        var entries = new List<Entity>();
        for (var index = 0; index < spaces.Count; index++)
            foreach (var (number, column) in ColumnsOf(spaces[index]).Index())
                if (spaces[index].Eigenvalue.Value is not null && column.Any(ResultDecimals.TellsMoreThan) && !column.Any(MathVariables.HasAny))
                {
                    positions.Add(new(index, number));
                    entries.AddRange(column);
                }

        if (entries.Count == 0)
            return all;

        var size = spaces[0].Vectors.RowCount;
        var decimals = workspace.Writer.DecimalsOf(entries, position => NameOf(positions[position / size].Key, positions[position / size].Value, position % size));
        if (decimals.Texts.Count == 0)
            return all;

        this.Digits = Math.Min(this.Digits, decimals.Digits);
        foreach (var (index, position) in positions.Index())
            all[position.Key][position.Value] = [..decimals.Texts.Skip(index * size).Take(size)];

        return all;
    }

    private IReadOnlyList<string> DecimalsAt(Eigenspace space, int column, Entity.Number.Complex root)
    {
        token.ThrowIfCancellationRequested();
        return [..Enumerable.Range(0, space.Vectors.RowCount).Select(row =>
        {
            if (space.Vectors.Exact[row, column].IsZero)
                return "0";

            Entity[] coefficients = [..space.Vectors.Exact[row, column].Numerator.CoefficientsOf(unknown).Select(workspace.Arithmetic.Writer.Write)];
            return MathFormatting.FormatNumber(RootRefinement.ValueAt(coefficients, root), ResultDecimals.DIGITS);
        })];
    }

    private static IEnumerable<Entity[]> ColumnsOf(Eigenspace space) => Enumerable.Range(0, space.Dimension).Select(column => Enumerable.Range(0, space.Vectors.RowCount).Select(row => space.Vectors[row, column]).ToArray());

    private static string NameOf(int index, int column, int row) => $"Entry {row + 1} of eigenvector {column + 1} of eigenvalue {index + 1}";
}