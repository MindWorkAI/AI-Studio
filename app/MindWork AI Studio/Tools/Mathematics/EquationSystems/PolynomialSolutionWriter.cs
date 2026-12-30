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
/// <param name="parameters">The free parameters of the call.</param>
/// <param name="issues">The issues of the result.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class PolynomialSolutionWriter(MatrixWorkspace workspace, EquationSystem system, SystemParameters parameters, List<string> issues, CancellationToken token)
{
    /// <summary>
    /// The precision at which solutions are put into their order.
    /// </summary>
    private const int PRECISION = 60;

    private readonly ExactArithmetic arithmetic = workspace.Arithmetic;

    private readonly PolynomialRootFinder finder = new(workspace.Arithmetic, token);

    /// <summary>
    /// The roots which were computed already, since several solutions may share a polynomial.
    /// </summary>
    private readonly Dictionary<UnknownRoot, CertainRoots?> knownRoots = [];

    /// <summary>
    /// Writes the solutions: the numbers by their size, and what holds for the roots of a polynomial at the end.
    /// </summary>
    /// <param name="solutions">The solutions.</param>
    /// <returns>The solutions in the order of the result.</returns>
    /// <exception cref="MathComputationException">The solutions are too large.</exception>
    public IReadOnlyList<SystemSolution> Write(IReadOnlyList<PolynomialSolution> solutions)
    {
        PolynomialSolution[] certain = [..solutions.Where(solution => solution.Root is null)];

        // Many solutions of a system are combinations of few values, each of which is written once:
        ExactFraction[] values = [..certain.Where(solution => solution.Indices.Count == 0).SelectMany(solution => solution.Values).Distinct()];
        var texts = values.Length == 0 ? [] : values.Zip(workspace.Writer.Write(ExactMatrix.Of(1, values.Length, (_, column) => values[column])).Entries).ToDictionary(pair => pair.First, pair => pair.Second);

        // Simplifying makes e^(z/5) of (e^z)^(1/5), which for z = 2 * pi * i * n is another of the five roots:
        foreach (var solution in certain.Where(solution => solution.Indices.Count > 0))
            foreach (var value in solution.Values)
                texts.TryAdd(value, this.WriteFamily(value, solution.Indices));

        SystemSolution[] written = [..certain.Select(solution => this.Complete(solution, new([..solution.Values.Select(value => texts[value])], solution.Indices)))];
        SystemSolution[] ordered = written.Any(solution => solution.Values.Any(MathVariables.HasAny)) ? written : [..this.Sort(written)];
        return [..ordered, ..solutions.Where(solution => solution.Root is not null).Select((solution, index) => this.WriteRoots(solution, solution.Root!, ordered.Length + index + 1))];
    }

    /// <summary>
    /// Writes the terms with an index apart from the rest, as in pi / 6 + 2 * pi * n instead of (12 * pi * n + pi) / 6.
    /// </summary>
    private Entity WriteFamily(ExactFraction value, IReadOnlyList<SolutionIndex> indices)
    {
        HashSet<int> positions = [..indices.Select(index => this.arithmetic.Ring.UnknownFor(index.Variable).Unknowns.Single())];
        var coefficients = value.Numerator.CoefficientsBy(positions.Contains);
        if (coefficients.Count <= 1 || value.Denominator.Unknowns.Any(positions.Contains))
            return this.arithmetic.Writer.Write(value);

        var parts = coefficients
            .OrderByDescending(part => part.Key.IsOne)
            .ThenByDescending(part => part.Key)
            .Select(part => this.arithmetic.Cancellation.Cancel(this.arithmetic.Fractions.Of(this.arithmetic.Ring.Multiply(part.Value, ExactPolynomial.Of(ExactTerm.ONE with { Monomial = part.Key }, 1)), value.Denominator)))
            .ToLookup(part => ExactWriter.IsNegativeThroughout(part.Numerator));

        // 2 * pi * n - pi / 3 is easier to read than -pi / 3 + 2 * pi * n:
        return parts[false].Any()
            ? parts[true].Aggregate(parts[false].Select(this.arithmetic.Writer.Write).Aggregate((sum, part) => sum + part), (sum, part) => sum - this.arithmetic.Writer.Write(part with { Numerator = part.Numerator.Negated() }))
            : this.arithmetic.Writer.Write(value);
    }

    private SystemSolution WriteRoots(PolynomialSolution solution, UnknownRoot root, int number)
    {
        token.ThrowIfCancellationRequested();
        var unknown = system.Unknowns[root.Unknown];
        var polynomial = workspace.Writer.WritePolynomial(ExactFraction.Of(root.Polynomial), root.Unknown);
        return this.Complete(solution, new([..solution.Values.Select(value => this.Write(value, root.Unknown))], [])
        {
            Roots = new(unknown, polynomial, this.NumbersOf(solution, root, polynomial, unknown, number)),
        });
    }

    /// <summary>
    /// Numbers the free parameters of a solution, and adds its condition.
    /// </summary>
    private SystemSolution Complete(PolynomialSolution solution, SystemSolution written)
    {
        var free = parameters.FreeIn(solution.Values);
        var conditions = solution.Conditions;
        if (workspace.Writer.ConditionOf(solution.NonZeroValues) is { } nonZero)
            conditions = [nonZero, ..conditions];

        return written with
        {
            Values = [..written.Values.Select(Number)],
            Roots = written.Roots is { } roots ? roots with { Polynomial = Number(roots.Polynomial) } : null,
            FreeParameterCount = free.Count,
            Condition = conditions.Count == 0 ? null : Number(conditions.Aggregate((all, condition) => new Entity.Andf(all, condition))),
        };

        Entity Number(Entity part) => parameters.Number(part, free);
    }

    /// <summary>
    /// Writes a polynomial with one denominator below all of its terms, which keeps it short and quick to check.
    /// </summary>
    private Entity Write(ExactFraction value, int unknown)
    {
        var numerator = workspace.Writer.WritePolynomial(ExactFraction.Of(value.Numerator), unknown);
        return value.Denominator.IsOne ? numerator : numerator / this.arithmetic.Writer.Write(value.Denominator);
    }

    private IReadOnlyList<IReadOnlyList<Entity.Number.Complex>> NumbersOf(PolynomialSolution solution, UnknownRoot root, Entity polynomial, Entity.Variable unknown, int number)
    {
        if (MathVariables.FreeIn(polynomial).Any(variable => variable != unknown) || solution.Values.Any(value => value.Numerator.Unknowns.Concat(value.Denominator.Unknowns).Any(position => position != root.Unknown && this.arithmetic.Ring.Unknowns[position].Kind is ExactUnknownKind.VARIABLE or ExactUnknownKind.FUNCTION)))
        {
            issues.Add($"Solution {number}: the polynomial has variables, so there are neither values nor decimals for its roots.");
            return [];
        }

        if (!this.knownRoots.TryGetValue(root, out var roots))
            this.knownRoots[root] = roots = this.finder.Find(root.Polynomial, root.Unknown);

        if (roots is null)
        {
            issues.Add($"Solution {number}: {this.finder.DescribeMissingRoots(root.Polynomial, root.Unknown)}");
            return [];
        }

        IReadOnlyList<Entity.Number.Complex>?[] values = [..solution.Values.Select((value, position) => position == root.Unknown ? roots.Numbers : roots.ValuesOf(value))];
        if (values.All(atRoots => atRoots is not null))
            return [..Enumerable.Range(0, roots.Numbers.Count).Select(index => (IReadOnlyList<Entity.Number.Complex>)[..values.Select(atRoots => atRoots![index])])];

        issues.Add($"Solution {number}: the terms of a value nearly cancel at a root of the polynomial, so its digits stay uncertain, and there are no decimals.");
        return [];
    }

    /// <summary>
    /// Puts solutions into their order: by the first unknown, then by the second one, and so on.
    /// </summary>
    private IEnumerable<SystemSolution> Sort(IReadOnlyList<SystemSolution> solutions)
    {
        var numbers = solutions.SelectMany(solution => solution.Values).Distinct().ToDictionary(value => value, value => NumericEvaluator.EvaluateAt(value, PRECISION));

        // The real parts of two conjugates may differ by their rounding:
        var context = EContext.ForPrecision(PRECISION / 2);
        return Enumerable.Range(0, system.Unknowns.Count).Aggregate(
            solutions.Select(solution => KeyValuePair.Create(solution, solution.Values.Select(value => numbers[value]).ToArray())).OrderBy(_ => 0),
            (ordered, unknown) => ordered.ThenBy(pair => pair.Value[unknown].RealPart.EDecimal.RoundToPrecision(context)).ThenBy(pair => pair.Value[unknown].ImaginaryPart.EDecimal.RoundToPrecision(context)),
            ordered => ordered.Select(pair => pair.Key));
    }
}