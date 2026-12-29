using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Finds all solutions of polynomial equations exactly.
/// </summary>
/// <remarks>
/// It makes a system easier step by step, and stops where nothing is left to do:<br/>
/// - An equation such as x + y = 7 gives the value of an unknown, which the others then do without.<br/>
/// - A product is 0 when one of its factors is, so it leads to a case for each of them, and so does an equation with one unknown.<br/>
/// - When there are fewer equations than unknowns, one of these may have any value and becomes a free parameter.<br/>
/// - Otherwise, SystemElimination combines the equations into others.<br/><br/>
/// None of these steps loses a solution, and in the end, each case makes all of its equations 0 or falls away. So these are all solutions,
/// and when no case is left, there is none. A case which no step helps with makes the answer incomplete.<br/><br/>
/// With given variables, this holds for nearly all of their values: every value a step divides by is among NonZeroValues. For a free
/// parameter, the values for which such a divisor is 0 are a case of their own instead, as x = 0 is for x * y = x.<br/><br/>
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="workspace">What the call computes with.</param>
/// <param name="system">The system.</param>
/// <param name="parameters">The free parameters of the call.</param>
/// <param name="logger">Hears about formulas whose values are no roots.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class PolynomialSystemSolver(MatrixWorkspace workspace, PolynomialSystem system, SystemParameters parameters, ILogger logger, CancellationToken token)
{
    private readonly ExactArithmetic arithmetic = workspace.Arithmetic;

    private readonly int[] unknowns = [..Enumerable.Range(0, system.UnknownCount)];

    private readonly List<PolynomialSolution> solutions = [];

    private readonly List<ExactPolynomial> nonZeroValues = [..system.GivenDivisors];

    /// <summary>
    /// The polynomials which cannot be taken apart, as far as they were tried.
    /// </summary>
    private readonly HashSet<ExactPolynomial> whole = [];

    private readonly Stack<SystemCase> open = new();

    /// <summary>
    /// The cases for the values of free parameters which a step does not hold for. They come last, since most of them have no solution, or none which is new.
    /// </summary>
    private readonly Queue<SystemCase> exceptions = new();

    /// <summary>
    /// The equations which made exceptions of a case, so that none of them comes twice.
    /// </summary>
    private readonly Dictionary<SystemCase, HashSet<ExactPolynomial>> knownExceptions = [];

    private bool isComplete = true;

    /// <summary>
    /// Solves the system.
    /// </summary>
    /// <returns>The solutions, and whether these are all.</returns>
    /// <exception cref="MathComputationException">The system has too many cases, its numbers get too long, or the work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public PolynomialSolutions Solve()
    {
        this.open.Push(new(system.Equations, new Dictionary<int, ExactFraction>()));
        for (var count = 1; this.open.TryPop(out var current) || this.exceptions.TryDequeue(out current); count++)
        {
            token.ThrowIfCancellationRequested();
            if (count > MathLimits.MAX_SYSTEM_CASES)
                throw new MathComputationException($"The system falls into more than {MathLimits.MAX_SYSTEM_CASES} cases, which is the limit of the tool.");

            foreach (var next in this.Advance(current).Reverse())
                this.open.Push(next);
        }

        return new(this.solutions, this.isComplete, this.nonZeroValues);
    }

    /// <summary>
    /// Takes the next step with a case.
    /// </summary>
    /// <param name="current">The case.</param>
    /// <returns>The cases it leads to; none when it is solved, when it has no solution, or when nothing helps with it.</returns>
    private IReadOnlyList<SystemCase> Advance(SystemCase current)
    {
        current = current with { Equations = [..current.Equations.Select(this.Clean).Where(equation => !equation.IsZero).Distinct()] };
        if (current.Equations.Where(equation => !system.HasUnknowns(equation)).OrderBy(this.arithmetic.DependsOnVariables).FirstOrDefault() is { } contradiction)
        {
            this.RequireNonZero(current, contradiction);
            return [];
        }

        // Nothing restricts an unknown which occurs in no equation any more:
        var used = current.Equations.SelectMany(equation => equation.Unknowns).ToHashSet();
        current = this.unknowns.Where(unknown => !current.Values.ContainsKey(unknown) && !used.Contains(unknown)).Aggregate(current, this.Free);
        if (current.Equations.Count == 0)
        {
            this.Accept(current);
            return [];
        }

        int[] unsolved = [..this.unknowns.Where(used.Contains)];
        if (this.FindIsolation(current.Equations, unsolved) is { } isolation)
        {
            this.RequireNonZero(current, isolation.Coefficient);
            return [this.Insert(this.Without(current, isolation.Equation), isolation.Unknown, this.Quotient(isolation.Rest.Negated(), isolation.Coefficient))];
        }

        if (unsolved is [var last])
            return current.Equations is [var single] ? this.SplitEquation(current, single) ?? this.AcceptRoots(current, new(last, single)) : [this.CombineTwo(current, last)];

        foreach (var equation in current.Equations.OrderBy(equation => equation.Terms.Count))
            if (this.SplitEquation(current, equation) is { } cases)
                return cases;

        return SystemStructure.FindFreeUnknown(current.Equations, unsolved, system.IsInFunction) is { } free ? [this.Free(current, free)] : this.Eliminate(current, unsolved);
    }

    /// <summary>
    /// Finds an equation which gives the value of an unknown: preferably without a condition, then the simplest one, and the last unknown, so that the first ones stay.
    /// </summary>
    private UnknownIsolation? FindIsolation(IReadOnlyList<ExactPolynomial> equations, int[] unsolved) => equations
        .SelectMany(equation => unsolved.Select(unknown => equation.CoefficientsOf(unknown) is [var rest, var coefficient] && !system.HasUnknowns(coefficient) ? new UnknownIsolation(equation, unknown, coefficient, rest) : null))
        .OfType<UnknownIsolation>()
        .OrderBy(isolation => this.arithmetic.DependsOnVariables(isolation.Coefficient))
        .ThenBy(isolation => system.DegreeOf(isolation.Rest))
        .ThenBy(isolation => isolation.Rest.Terms.Count)
        .ThenByDescending(isolation => isolation.Unknown)
        .FirstOrDefault();

    /// <summary>
    /// Splits a case by the factors of one of its equations, or by the roots of an equation of the second degree.
    /// </summary>
    /// <returns>The cases, or null when the equation has no factors.</returns>
    private IReadOnlyList<SystemCase>? SplitEquation(SystemCase current, ExactPolynomial equation)
    {
        if (this.whole.Contains(equation))
            return null;

        var others = this.Without(current, equation);
        if (this.unknowns.Where(equation.Unknowns.Contains).ToList() is [var unknown])
        {
            var polynomials = new UnivariatePolynomials(this.arithmetic, unknown);
            var factors = new PolynomialFactors(workspace, unknown, token).Of([system.HasGivenVariables(equation) ? polynomials.WithoutCommonFactor(equation) : equation]);
            if (factors is [{ Polynomial: var factor }] && polynomials.DegreeOf(factor) > 2)
            {
                this.whole.Add(factor);
                if (factor.Equals(equation))
                    return null;
            }

            this.RequireNonZero(current, factors.Select(found => found.Polynomial).Prepend(equation).Select(polynomial => polynomial.CoefficientsOf(unknown)[^1]));
            if (factors is not [{ Polynomial: var only }])
                return [..factors.Select(found => others with { Equations = [found.Polynomial, ..others.Equations] })];

            var values = new PolynomialRoots(this.arithmetic, unknown, logger, token).ValuesOf(only);
            return values is null ? [others with { Equations = [only, ..others.Equations] }] : [..values.Select(value => this.Insert(others, unknown, value))];
        }

        var factorization = this.arithmetic.Cancellation.FactorsOf(equation);
        ExactPolynomial[] parts = [..factorization.Factors.Select(part => part.Key).Where(system.HasUnknowns)];
        if (parts.Length == 1 && factorization.Factors.Count == 1 && factorization.Factors[0].Value == 1)
        {
            this.whole.Add(equation);
            return null;
        }

        this.RequireNonZero(current, factorization.Factors.Select(part => part.Key).Where(part => !system.HasUnknowns(part)));
        return [..parts.Select(part => others with { Equations = [part, ..others.Equations] })];
    }

    /// <summary>
    /// Replaces two equations with the same single unknown by one, whose solutions are what both have in common.
    /// </summary>
    private SystemCase CombineTwo(SystemCase current, int unknown)
    {
        var polynomials = new UnivariatePolynomials(this.arithmetic, unknown);
        if (current.Equations.OrderBy(polynomials.DegreeOf).ToList() is not [var first, var second, .. var others])
            throw new InvalidOperationException("There are no two equations to combine.");

        var common = polynomials.CommonDivisorOf(first, second);
        if (system.HasGivenVariables(first) || system.HasGivenVariables(second))
        {
            // For some values of the given variables, the other factors may have a common root as well:
            this.RequireNonZero(current, [first.CoefficientsOf(unknown)[^1], second.CoefficientsOf(unknown)[^1], common.CoefficientsOf(unknown)[^1]]);
            if (this.ResultantOf(polynomials, polynomials.QuotientOf(first, common), polynomials.QuotientOf(second, common)) is { } resultant)
                this.RequireNonZero(current, resultant);
        }

        return current with { Equations = [common, ..others] };
    }

    /// <summary>
    /// Combines the equations of a case into easier ones.
    /// </summary>
    private IReadOnlyList<SystemCase> Eliminate(SystemCase current, int[] unsolved)
    {
        if (new SystemElimination(workspace, unsolved, token).FindConsequences(current.Equations) is not { } found)
        {
            this.isComplete = false;
            return [];
        }

        this.RequireNonZero(current, found.NonZeroValues);
        if (found.Values.Count > 0)
        {
            // Only the remainders are left of the equations, which are 0 already in nearly every case:
            var polynomial = this.Clean(found.Equations[0]);
            var polynomials = new UnivariatePolynomials(this.arithmetic, unsolved.Single(unknown => !found.Values.ContainsKey(unknown)));
            var next = found.Values.Aggregate(current, (all, value) => this.Insert(all, value.Key, value.Value));
            return [next with { Equations = [polynomial, ..next.Equations.Select(equation => polynomials.Divide(ExactFraction.Of(equation), polynomial).Remainder.Numerator)] }];
        }

        foreach (var equation in found.Equations.Select(this.Clean).Except(current.Equations))
        {
            var next = current with { Equations = [equation, ..current.Equations] };
            if (system.DegreeOf(equation) <= 1)
                return [next];

            if (this.SplitEquation(next, equation) is { } cases)
                return cases;
        }

        this.isComplete = false;
        return [];
    }

    /// <summary>
    /// Takes a case for a solution, unless it makes a divisor of the system 0.
    /// </summary>
    private void Accept(SystemCase current)
    {
        ExactFraction[] values = [..this.unknowns.Select(unknown => current.Values[unknown])];
        var divisors = values.Select(value => value.Denominator).ToList();
        foreach (var divisor in system.Divisors)
        {
            var value = this.ValueOf(divisor, current.Values).Numerator;
            if (this.arithmetic.ZeroTest.IsZero(value))
                return;

            divisors.Add(value);
        }

        this.Add(values, null, divisors);
    }

    /// <summary>
    /// Takes the roots of a polynomial for solutions, except for those which make a divisor of the system 0.
    /// </summary>
    /// <returns>The case without the roots which fell away, or none when the solutions were accepted.</returns>
    private IReadOnlyList<SystemCase> AcceptRoots(SystemCase current, UnknownRoot root)
    {
        var polynomials = new UnivariatePolynomials(this.arithmetic, root.Unknown);
        var divisors = new List<ExactPolynomial>();
        foreach (var divisor in system.Divisors)
        {
            var value = this.Clean(polynomials.Divide(this.ValueOf(divisor, current.Values), root.Polynomial).Remainder.Numerator);
            if (value.IsZero)
                return [];

            var common = polynomials.CommonDivisorOf(root.Polynomial, value);
            var rest = polynomials.QuotientOf(root.Polynomial, common);
            if ((system.HasGivenVariables(root.Polynomial) || system.HasGivenVariables(value)) && this.ResultantOf(polynomials, rest, value) is { } resultant)
            {
                this.RequireNonZero(current, resultant);
                divisors.Add(resultant);
            }

            if (polynomials.DegreeOf(common) > 0)
                return [current with { Equations = [rest] }];
        }

        var unknown = ExactFraction.Of(ExactPolynomial.Of(new(0, ExactMonomial.PowerOf(root.Unknown)), 1));
        ExactFraction[] values = [..this.unknowns.Select(position => position == root.Unknown ? unknown : this.arithmetic.Cancellation.Cancel(polynomials.Divide(current.Values[position], root.Polynomial).Remainder))];
        this.Add(values, root, [..values.Select(value => value.Denominator), ..divisors]);
        return [];
    }

    /// <summary>
    /// Adds a solution, unless another case led to the same one, or to one with free unknowns which it is a part of.
    /// </summary>
    /// <param name="values">The value of each unknown.</param>
    /// <param name="root">The unknown whose values only a polynomial describes, or null.</param>
    /// <param name="divisors">What must not be 0 for the solution to hold.</param>
    private void Add(ExactFraction[] values, UnknownRoot? root, List<ExactPolynomial> divisors)
    {
        var factors = divisors.Where(this.arithmetic.DependsOnVariables).Distinct().SelectMany(divisor => this.arithmetic.Cancellation.FactorsOf(divisor).Factors).Select(factor => factor.Key).ToLookup(parameters.AreIn);
        this.nonZeroValues.AddRange(factors[false]);
        var solution = new PolynomialSolution(values, root, [..factors[true].Distinct()]);
        if (this.solutions.Any(other => this.IsPartOf(solution, other)))
            return;

        this.solutions.RemoveAll(other => this.IsPartOf(other, solution));
        this.solutions.Add(solution);
    }

    private bool IsPartOf(PolynomialSolution solution, PolynomialSolution other)
    {
        if (!Equals(other.Root, solution.Root))
            return false;

        var free = parameters.FreeIn(other.Values);
        return other.Values.Zip(solution.Values).All(pair => (free.Count == 0 ? pair.First : parameters.ValueFor(pair.First, free, solution.Values)) is { } value && this.AreEqual(value, pair.Second));
    }

    private bool AreEqual(ExactFraction first, ExactFraction second)
    {
        var difference = this.arithmetic.Fractions.Subtract(first, second).Numerator;
        if (difference.IsZero || this.arithmetic.Ring.AreIndependent(difference.Unknowns))
            return difference.IsZero;

        // Digits are enough to tell solutions apart: at worst, one of them is listed twice, but none is missing. ZeroTest would take the
        // whole result for uncertain:
        return NumericCheck.AreEqual(this.arithmetic.Writer.Write(difference), Entity.Number.Integer.Zero) is not NumericCheckOutcome.FAILED && this.arithmetic.ZeroTest.IsZero(difference);
    }

    /// <summary>
    /// The value which is 0 exactly where two polynomials have a common root, or null when both of them are numbers.
    /// </summary>
    private ExactPolynomial? ResultantOf(UnivariatePolynomials polynomials, ExactPolynomial first, ExactPolynomial second) => polynomials.DegreeOf(first) + polynomials.DegreeOf(second) > 0
        ? workspace.Elimination.DeterminantOf(polynomials.SylvesterMatrixOf(first, second)).Numerator
        : null;

    private void RequireNonZero(SystemCase current, IEnumerable<ExactPolynomial> values)
    {
        foreach (var value in values)
            this.RequireNonZero(current, value);
    }

    /// <summary>
    /// Notes that a step holds only where a value is not 0.
    /// </summary>
    private void RequireNonZero(SystemCase current, ExactPolynomial value)
    {
        if (current.Origin is not { } origin || !parameters.AreIn(value))
        {
            this.nonZeroValues.Add(value);
            return;
        }

        // Back where the unknown was not free yet, the value being 0 is one more equation:
        if (parameters.PutBack(value) is not { } putBack || this.Clean(putBack) is not { IsZero: false } equation || origin.Equations.Contains(equation))
        {
            this.isComplete = false;
            return;
        }

        if (!this.knownExceptions.TryGetValue(origin, out var known))
            this.knownExceptions[origin] = known = [];

        if (known.Add(equation))
            this.exceptions.Enqueue(origin with { Equations = [equation, ..origin.Equations] });
    }

    /// <summary>
    /// Lets an unknown have any value, which the others then depend on.
    /// </summary>
    private SystemCase Free(SystemCase current, int unknown) => this.Insert(current, unknown, parameters.For(unknown)) with { Origin = current.Origin ?? current };

    /// <summary>
    /// Puts the value of an unknown into the equations and the other values of a case.
    /// </summary>
    private SystemCase Insert(SystemCase current, int unknown, ExactFraction value)
    {
        var substitution = new ExactSubstitution(this.arithmetic, unknown, value);
        var values = current.Values.ToDictionary(pair => pair.Key, pair => substitution.Into(pair.Value));
        values[unknown] = value;
        return current with { Equations = [..current.Equations.Select(equation => substitution.Into(equation).Numerator)], Values = values };
    }

    private ExactFraction ValueOf(ExactPolynomial polynomial, IReadOnlyDictionary<int, ExactFraction> values) => values
        .Aggregate(ExactFraction.Of(polynomial), (value, pair) => new ExactSubstitution(this.arithmetic, pair.Key, pair.Value).Into(value));

    private SystemCase Without(SystemCase current, ExactPolynomial equation) => current with { Equations = [..current.Equations.Where(other => !other.Equals(equation))] };

    private ExactFraction Quotient(ExactPolynomial dividend, ExactPolynomial divisor) => this.arithmetic.Cancellation.Cancel(this.arithmetic.Fractions.Of(dividend, divisor));

    /// <summary>
    /// An equation without the terms whose coefficient is 0 only by its value, without a common number, and with a positive sign.
    /// </summary>
    private ExactPolynomial Clean(ExactPolynomial equation)
    {
        if (!this.arithmetic.Ring.AreIndependent(equation.Unknowns))
            equation = equation.CoefficientsBy(system.IsUnknown)
                .Where(term => !this.arithmetic.ZeroTest.IsZero(term.Value))
                .Select(term => this.arithmetic.Ring.Multiply(term.Value, ExactPolynomial.Of(new(0, term.Key), 1)))
                .Aggregate(ExactPolynomial.ZERO, this.arithmetic.Ring.Add);

        return equation.IsZero ? equation : UnivariatePolynomials.PrimitiveOf(equation);
    }
}