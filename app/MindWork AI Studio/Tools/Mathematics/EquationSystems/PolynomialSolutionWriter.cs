using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Turns the solutions of polynomial equations into expressions, together with the numbers of those which only a polynomial describes.
/// </summary>
/// <remarks>
/// Call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="workspace">What the call computes with.</param>
/// <param name="system">The system.</param>
/// <param name="issues">The issues of the result.</param>
/// <param name="logger">Hears about formulas whose values are no roots.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class PolynomialSolutionWriter(MatrixWorkspace workspace, EquationSystem system, List<string> issues, ILogger logger, CancellationToken token)
{
    /// <summary>
    /// The precision at which solutions are put into their order.
    /// </summary>
    private const int PRECISION = 60;

    private readonly ExactArithmetic arithmetic = workspace.Arithmetic;

    /// <summary>
    /// The roots which were computed already, since several solutions may share a polynomial.
    /// </summary>
    private readonly Dictionary<UnknownRoot, IReadOnlyList<Entity.Number.Complex>?> knownRoots = [];

    /// <summary>
    /// Writes the solutions: the numbers by their size, and what holds for the roots of a polynomial at the end.
    /// </summary>
    /// <param name="solutions">The solutions.</param>
    /// <returns>The solutions in the order of the result.</returns>
    /// <exception cref="MathComputationException">The solutions are too large.</exception>
    public IReadOnlyList<SystemSolution> Write(IReadOnlyList<PolynomialSolution> solutions)
    {
        PolynomialSolution[] values = [..solutions.Where(solution => solution.Root is null)];
        SystemSolution[] written = values.Length == 0 ? [] :
        [
            ..workspace.Writer.Write(ExactMatrix.Of(values.Length, system.Unknowns.Count, (row, column) => values[row].Values[column])).Entries
                .Chunk(system.Unknowns.Count)
                .Select(entries => new SystemSolution(entries, []))
        ];

        SystemSolution[] ordered = written.Any(solution => solution.Values.Any(MathVariables.HasAny)) ? written : [..this.Sort(written)];
        return [..ordered, ..solutions.Where(solution => solution.Root is not null).Select((solution, index) => this.WriteRoots(solution, solution.Root!, ordered.Length + index + 1))];
    }

    private SystemSolution WriteRoots(PolynomialSolution solution, UnknownRoot root, int number)
    {
        token.ThrowIfCancellationRequested();
        var unknown = system.Unknowns[root.Unknown];
        var polynomial = workspace.Writer.WritePolynomial(ExactFraction.Of(root.Polynomial), root.Unknown);
        return new([..solution.Values.Select(value => workspace.Writer.WritePolynomial(value, root.Unknown))], [])
        {
            Roots = new(unknown, polynomial, this.NumbersOf(solution, root, polynomial, unknown, number)),
        };
    }

    private IReadOnlyList<IReadOnlyList<Entity.Number.Complex>> NumbersOf(PolynomialSolution solution, UnknownRoot root, Entity polynomial, Entity.Variable unknown, int number)
    {
        if (MathVariables.FreeIn(polynomial).Any(variable => variable != unknown) || solution.Values.Any(value => value.Numerator.Unknowns.Concat(value.Denominator.Unknowns).Any(position => position != root.Unknown && this.arithmetic.Ring.Unknowns[position].Kind is ExactUnknownKind.VARIABLE or ExactUnknownKind.FUNCTION)))
        {
            issues.Add($"Solution {number}: the polynomial has variables, so there are neither values nor decimals for its roots.");
            return [];
        }

        if (!this.knownRoots.TryGetValue(root, out var roots))
            this.knownRoots[root] = roots = new PolynomialRoots(this.arithmetic, root.Unknown, logger, token).NumbersFor(root.Polynomial, polynomial, unknown);

        if (roots is null)
        {
            issues.Add($"Solution {number}: the tool knows no formula for the roots of the polynomial, so there are neither values nor decimals for them.");
            return [];
        }

        Entity[][] coefficients = [..solution.Values.Select(value => value.Numerator.CoefficientsOf(root.Unknown).Select(coefficient => this.arithmetic.Writer.Write(this.arithmetic.Fractions.Of(coefficient, value.Denominator))).ToArray())];
        return [..roots.Select(value => (IReadOnlyList<Entity.Number.Complex>)[..coefficients.Select((powers, position) => position == root.Unknown ? value : powers.Length == 0 ? Entity.Number.Integer.Zero : RootRefinement.ValueAt(powers, value))])];
    }

    /// <summary>
    /// Puts solutions into their order: by the first unknown, then by the second one, and so on.
    /// </summary>
    private IEnumerable<SystemSolution> Sort(IEnumerable<SystemSolution> solutions)
    {
        // The real parts of two conjugates may differ by their rounding:
        var context = EContext.ForPrecision(PRECISION / 2);
        return Enumerable.Range(0, system.Unknowns.Count).Aggregate(
            solutions.Select(solution => KeyValuePair.Create(solution, solution.Values.Select(value => NumericEvaluator.EvaluateAt(value, PRECISION)).ToArray())).OrderBy(_ => 0),
            (ordered, unknown) => ordered.ThenBy(pair => pair.Value[unknown].RealPart.EDecimal.RoundToPrecision(context)).ThenBy(pair => pair.Value[unknown].ImaginaryPart.EDecimal.RoundToPrecision(context)),
            ordered => ordered.Select(pair => pair.Key));
    }
}