using System.Globalization;

using AIStudio.Tools.Mathematics.ExactMatrices;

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
        Entity[][][] vectors = [..spaces.Select(ColumnsOf)];
        string[][][] texts = [..vectors.Select((space, index) => space.Select((entries, number) => entries.Select((entry, row) => MathFormatting.ToText(entry, NameOf(index, number, row))).ToArray()).ToArray())];
        var length = texts.Sum(space => space.Sum(entries => entries.Sum(entry => (long)entry.Length)));
        if (length > MathLimits.MAX_MATRIX_RESULT_LENGTH)
            throw new MathComputationException(string.Create(CultureInfo.InvariantCulture, $"The entries of the eigenvectors have {length:N0} characters together, but at most {MathLimits.MAX_MATRIX_RESULT_LENGTH:N0} are returned."));

        var decimals = this.DecimalsOfValues(spaces, vectors);
        return
        [
            ..vectors.Select((space, index) => (IReadOnlyList<Eigenvector>)
            [
                ..space.Select((entries, number) => spaces[index].Eigenvalue.Value is null
                    ? this.AtRoots(spaces[index], number, texts[index][number], roots[index])
                    : new Eigenvector(texts[index][number], ListOf(decimals[index][number]?.Texts), ListOf(decimals[index][number]?.RoundedTexts), !entries.Any(MathVariables.HasAny) && !entries.Any(ResultDecimals.TellsMoreThan)))
            ])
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
    /// An eigenvector whose entries hold for each root of a polynomial, with its decimals at these roots.
    /// </summary>
    private Eigenvector AtRoots(Eigenspace space, int column, string[] entries, IReadOnlyList<Entity.Number.Complex> roots)
    {
        if (roots.Count == 0)
            return new(entries, [], [], false);

        IReadOnlyList<Entity.Number.Complex>?[] coefficients = [..Enumerable.Range(0, space.Vectors.RowCount).Select(row => this.CoefficientsOf(space.Vectors.Exact[row, column]))];
        Entity.Number.Complex?[][] values = [..roots.Select(root => coefficients.Select(entry => entry is null ? null : RootRefinement.ValueAt(entry, root)).ToArray())];
        return new(entries, Format(values, ResultDecimals.DIGITS), Format(values, MathLimits.ROUNDED_DIGITS), false);
    }

    /// <summary>
    /// The numbers an entry consists of, which is a polynomial of the root; null stands for an entry which is 0 whatever the root.
    /// </summary>
    private IReadOnlyList<Entity.Number.Complex>? CoefficientsOf(ExactFraction entry)
    {
        token.ThrowIfCancellationRequested();
        return entry.IsZero ? null : RootRefinement.NumbersOf([..entry.Numerator.CoefficientsOf(unknown).Select(workspace.Arithmetic.Writer.Write)], token) ?? throw new MathComputationException("The digits of the decimals stay uncertain, since the terms of an entry nearly cancel.");
    }

    private static IReadOnlyList<IReadOnlyList<string>> Format(Entity.Number.Complex?[][] values, int digits) => [..values.Select(entries => (IReadOnlyList<string>)[..entries.Select(entry => entry is null ? "0" : MathFormatting.FormatNumber(entry, digits))])];

    private static IReadOnlyList<IReadOnlyList<string>> ListOf(IReadOnlyList<string>? texts) => texts is null ? [] : [texts];

    private static Entity[][] ColumnsOf(Eigenspace space) => [..Enumerable.Range(0, space.Dimension).Select(column => Enumerable.Range(0, space.Vectors.RowCount).Select(row => space.Vectors[row, column]).ToArray())];

    private static string NameOf(int index, int column, int row) => $"Entry {row + 1} of eigenvector {column + 1} of eigenvalue {index + 1}";
}