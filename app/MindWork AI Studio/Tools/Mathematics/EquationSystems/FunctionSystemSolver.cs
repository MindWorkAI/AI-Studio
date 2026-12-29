using System.Globalization;

using AIStudio.Tools.Mathematics.ExactMatrices;

using AngouriMath;

using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.EquationSystems;

/// <summary>
/// Finds the unknowns for which the functions of a system have the values which its polynomial equations give them.
/// </summary>
/// <remarks>
/// For tan(x) = y and y^2 = 3, these equations leave tan(p_1) = sqrt(3) and tan(p_1) = -sqrt(3) with x = p_1. From there on, each step solves
/// one equation for a variable and puts its value into the others, or takes the inverse of a function, see FunctionInverter. Whatever no step
/// helps with makes the answer incomplete.<br/><br/>
/// Taking the inverse of a function may give numbers which solve nothing, such as 4 for sqrt(x) = -2. So each solution has to solve the
/// equations as they were read.<br/><br/>
/// Make one for each call of a tool, and call it inside a computation of MathComputationService.
/// </remarks>
/// <param name="workspace">What the call computes with.</param>
/// <param name="functions">The system with its functions.</param>
/// <param name="parameters">The free parameters of the call.</param>
/// <param name="logger">Hears about formulas whose values are no roots.</param>
/// <param name="token">The cancellation token of the computation.</param>
public sealed class FunctionSystemSolver(MatrixWorkspace workspace, SystemFunctions functions, SystemParameters parameters, ILogger logger, CancellationToken token)
{
    /// <summary>
    /// The names of the indices, in the order in which they are taken.
    /// </summary>
    private static readonly string[] INDEX_NAMES = ["n", "m", "k", "l", "j"];

    /// <summary>
    /// The precision which tells whether a number is negative.
    /// </summary>
    private const int DIGITS = 50;

    /// <summary>
    /// What may be left of 0 with this precision.
    /// </summary>
    private static readonly EDecimal MAX_ROUNDING = EDecimal.FromString("1e-30");

    /// <summary>
    /// How many members of a family are compared where only their values tell whether an equation holds for all of them.
    /// </summary>
    private const int COMPARED_MEMBERS = 7;

    /// <summary>
    /// From which size on only their values tell whether two numbers are equal, by ExpressionSize. To read the roots of a polynomial of degree 4 takes half a second each.
    /// </summary>
    private const int LONG_NUMBERS = 60;

    private readonly ExactArithmetic arithmetic = workspace.Arithmetic;

    private readonly IndexPeriods periods = new(workspace.Arithmetic);

    private readonly IndexZeros zeros = new(workspace.Arithmetic);

    private readonly FunctionInverter inverter = new(workspace.Arithmetic, functions.NewVariable(), variable => functions.Polynomials.Unknowns.Contains(variable) || parameters.Contain(variable));

    private readonly HashSet<Entity.Variable> unknowns = [..functions.Polynomials.Unknowns];

    private readonly HashSet<string> usedNames = [..MathVariables.FreeIn(functions.System.Statement).Select(variable => variable.Name)];

    private readonly List<PolynomialSolution> solutions = [];

    private readonly List<ExactPolynomial> nonZeroValues = [];

    /// <summary>
    /// The checks without a condition. With sin(x) = 1/3 and sin(y) = 1/3, each value of x occurs in several solutions.
    /// </summary>
    private readonly Dictionary<Entity.Equalsf, NumericCheckOutcome> knownOutcomes = [];

    private bool isComplete;

    /// <summary>
    /// Whether AngouriMath found the inverse of a function, or only the values of long numbers told that they solve nothing. Either proves nothing.
    /// </summary>
    private bool hasUnprovedSteps;

    /// <summary>
    /// Solves the system.
    /// </summary>
    /// <param name="found">The solutions of its polynomial equations, in which each function is an unknown.</param>
    /// <returns>The solutions, and whether these are all. Without any, the answer is complete only when that is proved, as for sqrt(x) = -2.</returns>
    /// <exception cref="MathComputationException">The work of the call exceeds MathLimits.MAX_MATRIX_STEPS.</exception>
    public PolynomialSolutions Solve(PolynomialSolutions found)
    {
        this.isComplete = found.IsComplete;
        this.nonZeroValues.AddRange(found.NonZeroValues);
        var open = new Stack<FunctionCase>(found.Solutions.Reverse().Select(this.CaseOf));
        for (var count = 1; open.TryPop(out var current); count++)
        {
            token.ThrowIfCancellationRequested();
            if (count > MathLimits.MAX_SYSTEM_FUNCTION_STEPS)
            {
                this.isComplete = false;
                break;
            }

            try
            {
                foreach (var next in this.Advance(current).Reverse())
                    open.Push(next);
            }
            catch (MathComputationException)
            {
                // This case is too large, or a function has no value there. The others may still have solutions:
                this.isComplete = false;
            }
        }

        return new(this.solutions, this.isComplete && (this.solutions.Count > 0 || !this.hasUnprovedSteps), this.nonZeroValues);
    }

    private FunctionCase CaseOf(PolynomialSolution solution)
    {
        var count = functions.System.Unknowns.Count;
        Entity[] values = [..solution.Values.Select(this.arithmetic.Writer.Write)];
        var equations = functions.All.Select((function, index) => new Entity.Equalsf(this.Insert(function, values), values[count + index]));
        if (solution.Root is { } root)
            equations = equations.Prepend(new Entity.Equalsf(this.arithmetic.Writer.Write(root.Polynomial), Entity.Number.Integer.Zero));

        return new([..equations], values[..count], [..solution.NonZeroValues.Select(this.arithmetic.Writer.Write)], [], []);
    }

    /// <summary>
    /// Takes the next step with a case.
    /// </summary>
    /// <param name="current">The case.</param>
    /// <returns>The cases it leads to; none when it is solved, when it has no solution, or when nothing helps with it.</returns>
    private IReadOnlyList<FunctionCase> Advance(FunctionCase current)
    {
        var equations = new List<FunctionEquation>();
        foreach (var source in current.Equations)
        {
            if (CompareLongNumbers(source) is { } outcome)
            {
                if (outcome is NumericCheckOutcome.PASSED)
                    continue;

                this.hasUnprovedSteps = true;
                this.isComplete &= !HoldsForRealRoots(source);
                return [];
            }

            var equation = new Entity.Equalsf(this.periods.LeaveOut(source.Left, current.Indices), this.periods.LeaveOut(source.Right, current.Indices));
            var polynomial = this.arithmetic.Fractions.Subtract(this.arithmetic.Reader.Read(equation.Left), this.arithmetic.Reader.Read(equation.Right)).Numerator;
            if (this.NeverHolds(equation, polynomial))
                return [];

            if (this.arithmetic.ZeroTest.IsZero(polynomial))
                continue;

            var variables = this.UnknownVariablesOf(polynomial);
            if (variables.Count > 0)
            {
                equations.Add(new(source, equation, polynomial, variables));
                continue;
            }

            if (this.HasAnyOf(polynomial, current.Indices))
            {
                // With cos(2 * pi * n / 3) = 1, every third member of the family is a solution:
                if (this.periods.ClassesOf(equation, current.Indices) is { } classes)
                    return SplitBy(current, classes);

                if (this.HoldForAll(equation, current.Indices))
                    continue;

                if (!NumericCheck.AgreeSomewhere(equation.Left, equation.Right, current.Indices))
                {
                    this.isComplete = false;
                    return [];
                }

                current = current with { Conditions = [..current.Conditions, equation] };
                continue;
            }

            // sqrt(a^2) = a holds for half of all numbers:
            if (this.arithmetic.DependsOnVariables(polynomial) && NumericCheck.AgreeSomewhere(equation.Left, equation.Right, []))
            {
                current = current with { Conditions = [..current.Conditions, equation] };
                continue;
            }

            // It never holds, except for certain values of the given variables:
            if (this.arithmetic.DependsOnVariables(polynomial))
                this.nonZeroValues.Add(polynomial);

            this.isComplete &= !HoldsForRealRoots(source);
            return [];
        }

        if (equations.Count == 0)
        {
            // The cosine of arctan(4/3) + pi * n is 3/5 for one half of the family, and -3/5 for the other one:
            if (current.Values.Select(value => this.periods.ClassesOf(value, current.Indices)).FirstOrDefault(classes => classes is { Count: 2 }) is { } halves)
                return SplitBy(current, halves);

            return this.Accept(current);
        }

        var cases = this.Isolate(current, equations, 1) ?? this.Split(current, equations) ?? this.Isolate(current, [..equations.Where(equation => equation.Variables.Count == 1)], 2) ?? this.DivideByCosine(current, equations) ?? this.Invert(current, equations) ?? this.Isolate(current, equations, 2) ?? this.TurnIntoConditions(current, equations);
        this.isComplete &= cases is not null;
        return cases ?? [];
    }

    /// <summary>
    /// Whether an equation holds for no value of its variables, such as e^x = 0 and abs(x) = -1.
    /// </summary>
    private bool NeverHolds(Entity.Equalsf equation, ExactPolynomial polynomial) => this.arithmetic.DependsOnVariables(polynomial) && this.inverter.IsNeverZero(polynomial)
        || equation is (Entity.Absf, var value) && !MathVariables.HasAny(value) && NumericEvaluator.EvaluateAt(value, DIGITS) is var number && (number.RealPart.EDecimal.CompareTo(MAX_ROUNDING.Negate()) < 0 || number.ImaginaryPart.EDecimal.Abs().CompareTo(MAX_ROUNDING) > 0);

    private static IReadOnlyList<FunctionCase> SplitBy(FunctionCase current, IndexClasses classes) => [..Enumerable.Range(0, classes.Count).Select(rest => current.Insert(classes.Variable, classes.Count * classes.Variable + rest))];

    /// <summary>
    /// Compares two long numbers by their values.
    /// </summary>
    /// <returns>Whether they are equal, or null when they are no long numbers, or have no value.</returns>
    private static NumericCheckOutcome? CompareLongNumbers(Entity.Equalsf equation) => MathVariables.HasAny(equation) || ExpressionSize.Of(equation) <= LONG_NUMBERS || NumericCheck.AreEqual(equation.Left, equation.Right) is not (not NumericCheckOutcome.NOT_POSSIBLE and var outcome) ? null : outcome;

    /// <summary>
    /// Whether two numbers which differ are equal once the third root of -8 is -2, see RealRoots.
    /// </summary>
    /// <remarks>
    /// Somebody who computes with real numbers expects -8 as the solution of x^(1/3) = -2, so the answer must not claim that there is none.
    /// </remarks>
    private static bool HoldsForRealRoots(Entity.Equalsf equation) => !MathVariables.HasAny(equation)
        && (RealRoots.OccurIn(equation.Left) || RealRoots.OccurIn(equation.Right))
        && NumericCheck.AreEqual(RealRoots.WithPositiveBases(equation.Left), RealRoots.WithPositiveBases(equation.Right)) is NumericCheckOutcome.PASSED;

    /// <summary>
    /// Solves an equation for a variable which occurs in none of its functions.
    /// </summary>
    /// <param name="current">The case.</param>
    /// <param name="equations">The equations to choose from.</param>
    /// <param name="maxDegree">The highest power of the variable, 1 or 2.</param>
    /// <returns>The cases, or null when there is no such equation.</returns>
    private IReadOnlyList<FunctionCase>? Isolate(FunctionCase current, IReadOnlyList<FunctionEquation> equations, int maxDegree)
    {
        var isolation = equations
            .SelectMany(equation => equation.Variables.Select(variable => this.IsolationOf(equation, variable)))
            .OfType<VariableIsolation>()
            .Where(isolation => isolation.Coefficients.Count <= maxDegree + 1)
            .OrderBy(isolation => isolation.Coefficients.Count)
            .ThenBy(isolation => isolation.Equation.Polynomial.Terms.Count)
            .ThenByDescending(isolation => isolation.Position)
            .FirstOrDefault();

        if (isolation is null || new PolynomialRoots(this.arithmetic, isolation.Position, logger, token).ValuesOf(isolation.Equation.Polynomial) is not { } values)
            return null;

        var rest = this.RequireNonZero(current, isolation.Coefficients).Without(isolation.Equation.Source);
        return [..values.Distinct().Select(value => rest.Insert(isolation.Variable, this.arithmetic.Writer.Write(value)))];
    }

    private VariableIsolation? IsolationOf(FunctionEquation equation, Entity.Variable variable)
    {
        var position = this.PositionOf(variable);
        var coefficients = equation.Polynomial.CoefficientsOf(position);
        return coefficients.Count is 2 or 3 && !this.IsInFunctionOf(equation.Polynomial, variable) && this.UnknownVariablesOf(coefficients[^1]).Count == 0
            ? new(equation, variable, position, coefficients)
            : null;
    }

    /// <summary>
    /// Splits a case by the factors of an equation with a single variable, each of which is easier to solve.
    /// </summary>
    /// <returns>The cases, or null when no such equation has factors.</returns>
    private IReadOnlyList<FunctionCase>? Split(FunctionCase current, IReadOnlyList<FunctionEquation> equations)
    {
        foreach (var equation in equations.Where(equation => equation.Variables.Count == 1))
        {
            ExactPolynomial[] factors = [..this.arithmetic.Cancellation.FactorsOf(equation.Polynomial).Factors.Select(factor => factor.Key).Where(factor => this.UnknownVariablesOf(factor).Count > 0)];
            if (factors.Length <= 1)
                continue;

            var rest = current.Without(equation.Source);
            return [..factors.Select(factor => rest with { Equations = [new(this.arithmetic.Writer.Write(factor), Entity.Number.Integer.Zero), ..rest.Equations] })];
        }

        return null;
    }

    /// <summary>
    /// Turns 3 * sin(t) = 4 * cos(t) into tan(t) = 4/3. That loses nothing, since both are never 0 for the same angle.
    /// </summary>
    /// <returns>The case, or null when there is no such equation.</returns>
    private IReadOnlyList<FunctionCase>? DivideByCosine(FunctionCase current, IReadOnlyList<FunctionEquation> equations)
    {
        foreach (var equation in equations)
        {
            int[] positions = [..equation.Polynomial.Unknowns.Where(position => MathVariables.FreeIn(this.arithmetic.Ring.Unknowns[position].Expression).Any(this.IsUnknown))];
            if (positions.Length != 2 || positions.FirstOrDefault(position => this.arithmetic.Ring.Unknowns[position].Expression is Entity.Sinf, -1) is not (>= 0 and var sine))
                continue;

            var cosine = positions.Single(position => position != sine);
            var angle = this.arithmetic.Ring.Unknowns[sine].Expression.DirectChildren[0];
            if (!this.arithmetic.Ring.Unknowns[cosine].Expression.Equals(MathS.Cos(angle)))
                continue;

            if (equation.Polynomial.CoefficientsOf(sine) is not [var others, var sineFactor] || sineFactor.Unknowns.Contains(cosine) || others.CoefficientsOf(cosine) is not [{ IsZero: true }, var cosineFactor])
                continue;

            var rest = this.RequireNonZero(current, [cosineFactor, sineFactor]).Without(equation.Source);
            return [rest with { Equations = [new(MathS.Tan(angle), this.arithmetic.Writer.Write(this.arithmetic.Fractions.Of(cosineFactor.Negated(), sineFactor))), ..rest.Equations] }];
        }

        return null;
    }

    /// <summary>
    /// Takes the inverse of a function, such as the sine in sin(x + y) = 0.
    /// </summary>
    /// <remarks>
    /// Of several equations, the one with the fewest families is best: ln(x + 1) = 0 has the solution 0, and whether that solves sin(x) = 0 as well is quick to tell.
    /// </remarks>
    /// <returns>The cases, or null when there is no function whose inverse is known.</returns>
    private IReadOnlyList<FunctionCase>? Invert(FunctionCase current, IReadOnlyList<FunctionEquation> equations)
    {
        FunctionEquation? best = null;
        Inversion? bestInversion = null;
        foreach (var equation in equations)
        {
            token.ThrowIfCancellationRequested();
            if (this.inverter.Invert(equation.Equation) is not { } inversion || bestInversion is not null && FamiliesOf(inversion) >= FamiliesOf(bestInversion))
                continue;

            best = equation;
            bestInversion = inversion;
        }

        if (best is null || bestInversion is null)
            return null;

        // For every second member of x = pi/6 + pi * n, cos(x - y + pi/3) + cos(3 * x + y) = 0 holds for any y:
        if (bestInversion.NonZeroValues.Any(value => this.HasAnyOf(value, current.Indices)) && this.periods.ClassesOf(best.Equation, current.Indices) is { } classes)
            return SplitBy(current, classes);

        this.hasUnprovedSteps = true;
        var rest = bestInversion.NonZeroValues.Aggregate(current, (all, value) => this.RequireNonZero(all, [ExactPolynomial.ZERO, value])).Without(best.Source);
        return [..bestInversion.Members.Select(member => this.Take(rest, best.Equation, bestInversion.Inner, member)).OfType<FunctionCase>()];

        int FamiliesOf(Inversion inversion) => inversion.Members.Sum(member => member.Indices.Count);
    }

    /// <summary>
    /// Leaves equations such as sqrt(p_1^2) = p_1 as conditions of the solution: they hold for a whole range of the free parameters, such as all numbers from 0 on.
    /// </summary>
    /// <returns>The case, or null when the equations have other unknowns, or when no value tried solves them.</returns>
    private IReadOnlyList<FunctionCase>? TurnIntoConditions(FunctionCase current, IReadOnlyList<FunctionEquation> equations) =>
        equations.All(equation => equation.Variables.All(parameters.Contain) && NumericCheck.AgreeSomewhere(equation.Equation.Left, equation.Equation.Right, current.Indices))
            ? [current with { Equations = [], Conditions = [..current.Conditions, ..equations.Select(equation => equation.Equation)] }]
            : null;

    /// <summary>
    /// Adds to a case what the part of an equation with the unknowns has to be.
    /// </summary>
    /// <returns>The case, or null when the value has variables which the equation does not have, such as an angle for abs(x) = 2.</returns>
    private FunctionCase? Take(FunctionCase current, Entity.Equalsf equation, Entity inner, SolutionMember member)
    {
        // A second family needs an index with another name:
        var names = this.usedNames.Concat(current.Indices.Select(index => index.Variable.Name)).ToHashSet();
        var value = member.Value;
        var indices = new List<SolutionIndex>();
        foreach (var index in member.Indices)
        {
            var renamed = names.Add(index.Variable.Name) ? index.Variable : MathS.Var(NextName(names, member.Indices));
            value = value.Substitute(index.Variable, renamed);
            indices.Add(index with { Variable = renamed });
        }

        HashSet<Entity.Variable> known = [..MathVariables.FreeIn(equation), ..indices.Select(index => index.Variable)];
        if (MathVariables.FreeIn(value).Any(free => !known.Contains(free)))
        {
            this.isComplete = false;
            return null;
        }

        var next = current with { Indices = [..current.Indices, ..indices] };
        if (value is Entity.Providedf provided)
        {
            value = provided.Expression;
            next = next with { Conditions = [..next.Conditions, provided.Predicate] };
        }

        return inner is Entity.Variable variable
            ? next.Insert(variable, value)
            : next with { Equations = [new(inner, value), ..next.Equations] };
    }

    private static string NextName(HashSet<string> names, IReadOnlyList<SolutionIndex> others)
    {
        var name = INDEX_NAMES.Concat(Enumerable.Range(1, int.MaxValue).Select(number => string.Create(CultureInfo.InvariantCulture, $"n_{number}"))).First(name => !names.Contains(name) && others.All(other => other.Variable.Name != name));
        names.Add(name);
        return name;
    }

    /// <summary>
    /// Takes a case without any equations left for a solution, unless its values solve nothing.
    /// </summary>
    /// <returns>The parts of its family when only some of them may solve the system, or else none.</returns>
    private IReadOnlyList<FunctionCase> Accept(FunctionCase current)
    {
        ExactPolynomial[] nonZero = [..current.NonZeroValues.Select(value => this.arithmetic.Reader.Read(this.periods.LeaveOut(value, current.Indices)).Numerator)];
        if (nonZero.Any(this.IsSurelyZero))
            return [];

        ExactFraction[] values = [..current.Values.Select(value => this.arithmetic.Cancellation.Cancel(this.arithmetic.Reader.Read(this.periods.LeaveOut(value, current.Indices))))];
        var free = parameters.FreeIn(values);
        if (values.SelectMany(value => this.UnknownVariablesOf(value.Numerator).Concat(this.UnknownVariablesOf(value.Denominator))).Distinct().Count() > free.Count)
        {
            this.isComplete = false;
            return [];
        }

        var isNumber = values.All(value => !this.arithmetic.DependsOnVariables(value.Numerator) && !this.arithmetic.DependsOnVariables(value.Denominator));
        Entity[] conditions = [..current.Conditions.Select(this.Simplify).Where(MathVariables.HasAny)];
        Entity[] written = [..values.Select(this.arithmetic.Writer.Write)];
        var inserted = current.Indices.Count == 0 ? null : this.periods.LeaveOut(this.Insert(functions.System.Statement, written), current.Indices);
        if (inserted?.Nodes.Any(node => node is Entity.Tanf or Entity.Cotanf && HasNoValue(node)) is true)
        {
            // For x = pi * n, cotan(x) * tan(x) = 0 has no value:
            this.hasUnprovedSteps = true;
            return [];
        }

        var outcome = this.Check(written, current.Indices, ConditionOf(conditions));

        // For x = pi * n / 2, tan(x) * sin(2 * x) = 0 has a value only for every other member:
        if (outcome is not NumericCheckOutcome.PASSED && inserted is not null && this.periods.ClassesOf(inserted, current.Indices) is { } classes)
            return SplitBy(current, classes);

        switch (outcome)
        {
            // An inverse function led to a number which solves nothing:
            case NumericCheckOutcome.FAILED when isNumber:
                this.hasUnprovedSteps = true;
                return [];

            // No value tried fulfills sqrt(a) = a and sqrt(a) = -a at once:
            case NumericCheckOutcome.FAILED:
            case NumericCheckOutcome.NOT_POSSIBLE when isNumber || conditions.Length > 0:
                this.isComplete = false;
                return [];
        }

        ILookup<bool, ExactPolynomial> ofSolution = nonZero.Concat(values.Select(value => value.Denominator)).Concat(free.Count == 0 ? [] : this.DivisorsOf(written)).Distinct().Where(value => this.arithmetic.DependsOnVariables(value) && !this.inverter.IsNeverZero(value) && !this.zeros.IsNeverZero(value, current.Indices)).ToLookup(value => parameters.AreIn(value) || this.HasAnyOf(value, current.Indices));
        this.nonZeroValues.AddRange(ofSolution[false]);
        if (!this.solutions.Any(other => other.Indices.Count == current.Indices.Count && other.Values.SequenceEqual(values) && other.Conditions.SequenceEqual(conditions)))
            this.solutions.Add(new(values, null, [..ofSolution[true]]) { Indices = current.Indices, Conditions = conditions });

        return [];
    }

    /// <summary>
    /// What must not be 0 so that each function of a free parameter has a value, such as cos(p_1) for tan(p_1).
    /// </summary>
    /// <remarks>
    /// The equation itself may lose it: tan(x) * cos(x) = sin(x) holds for any value but pi / 2 and the like.
    /// </remarks>
    private IEnumerable<ExactPolynomial> DivisorsOf(IReadOnlyList<Entity> values) => this.Insert(functions.System.Statement, values).Nodes
        .Where(node => MathVariables.FreeIn(node).Any(parameters.Contain))
        .Select(node => node switch
        {
            Entity.Tanf(var angle) => MathS.Cos(angle),
            Entity.Cotanf(var angle) => MathS.Sin(angle),
            Entity.Logf(_, var antilogarithm) => antilogarithm,
            _ => null,
        })
        .OfType<Entity>()
        .Select(divisor => this.arithmetic.Reader.Read(divisor).Numerator);

    /// <summary>
    /// Compares both sides of every equation of the system as it was read.
    /// </summary>
    /// <returns>Failed when they differ, or when a side has no value, such as ln(0).</returns>
    private NumericCheckOutcome Check(IReadOnlyList<Entity> values, IReadOnlyList<SolutionIndex> indices, Entity? condition)
    {
        var result = NumericCheckOutcome.PASSED;
        foreach (var equation in functions.System.Equations)
        {
            token.ThrowIfCancellationRequested();
            var inserted = new Entity.Equalsf(this.Insert(equation.Left, values), this.Insert(equation.Right, values));
            if (condition is not null || !this.knownOutcomes.TryGetValue(inserted, out var outcome))
                outcome = NumericCheck.AreEqual(inserted.Left, inserted.Right, indices, condition);

            if (condition is null)
                this.knownOutcomes[inserted] = outcome;

            if (outcome is NumericCheckOutcome.FAILED || outcome is NumericCheckOutcome.NOT_POSSIBLE && (HasNoValue(inserted.Left) || HasNoValue(inserted.Right)))
                return NumericCheckOutcome.FAILED;

            if (outcome is NumericCheckOutcome.NOT_POSSIBLE)
                result = NumericCheckOutcome.NOT_POSSIBLE;
        }

        return result;
    }

    private bool IsSurelyZero(ExactPolynomial value)
    {
        try
        {
            return this.arithmetic.ZeroTest.IsZero(value);
        }
        catch (MathComputationException)
        {
            // Nothing decides about lambertw(n, 1), so it becomes a condition of the solution:
            return false;
        }
    }

    private static Entity? ConditionOf(IReadOnlyList<Entity> conditions) => conditions.Count == 0 ? null : conditions.Aggregate((all, condition) => new Entity.Andf(all, condition));

    /// <summary>
    /// Writes both sides of the comparisons in a condition anew, which contain whatever was inserted into them.
    /// </summary>
    private Entity Simplify(Entity condition)
    {
        return condition.Replace(node => node switch
        {
            Entity.Equalsf(var left, var right) => new Entity.Equalsf(Write(left), Write(right)),
            Entity.Argf(var number) => new Entity.Argf(Write(number)),
            _ => node,
        }).InnerSimplified;

        Entity Write(Entity expression) => this.arithmetic.Writer.Write(this.arithmetic.Cancellation.Cancel(this.arithmetic.Reader.Read(expression)));
    }

    private static bool HasNoValue(Entity side)
    {
        if (MathVariables.HasAny(side))
            return false;

        MathGuards.CheckValueAtPoint(side);
        return side.Evaled is Entity.Number.Complex { IsFinite: false };
    }

    private bool HoldForAll(Entity.Equalsf equation, IReadOnlyList<SolutionIndex> indices)
    {
        // The members of several families are combined in a different way each time:
        return Enumerable.Range(0, COMPARED_MEMBERS).All(member =>
        {
            var assignment = indices.Index().ToDictionary(index => index.Item.Variable, index => (Entity)(member * (index.Index + 1) % COMPARED_MEMBERS - COMPARED_MEMBERS / 2));
            return NumericCheck.AreEqual(NumericCheck.Substitute(equation.Left, assignment), NumericCheck.Substitute(equation.Right, assignment)) is NumericCheckOutcome.PASSED;
        });
    }

    /// <summary>
    /// Notes that a step holds only where the leading coefficient of an equation is not 0.
    /// </summary>
    private FunctionCase RequireNonZero(FunctionCase current, IReadOnlyList<ExactPolynomial> coefficients)
    {
        var leading = coefficients[^1];
        if (!this.arithmetic.DependsOnVariables(leading))
            return current;

        if (!this.HasAnyOf(leading, current.Indices))
        {
            this.nonZeroValues.Add(leading);
            return current;
        }

        if (this.zeros.IsNeverZero(leading, current.Indices))
            return current;

        // Where the coefficient is 0 for a member of the family, 2 * pi * n * x = 1 has no solution, but others may hold for any value:
        var rest = this.zeros.ValueWhereZero(leading, coefficients[0], current.Indices);
        if (coefficients.Count > 2 || this.HasAnyOf(rest, current.Indices) || this.UnknownVariablesOf(rest).Count > 0 || this.arithmetic.ZeroTest.IsZero(rest))
            this.isComplete = false;
        else if (this.arithmetic.DependsOnVariables(rest))
            this.nonZeroValues.Add(rest);

        return current with { NonZeroValues = [..current.NonZeroValues, this.arithmetic.Writer.Write(leading)] };
    }

    private Entity Insert(Entity expression, IReadOnlyList<Entity> values) => functions.System.Unknowns.Zip(values).Aggregate(expression, (inserted, pair) => inserted.Substitute(pair.First, pair.Second));

    private int PositionOf(Entity.Variable variable) => this.arithmetic.Ring.UnknownFor(variable).Unknowns.Single();

    private bool IsInFunctionOf(ExactPolynomial polynomial, Entity.Variable variable) => polynomial.Unknowns.Select(position => this.arithmetic.Ring.Unknowns[position]).Any(unknown => unknown.Kind is ExactUnknownKind.FUNCTION && unknown.Expression.ContainsNode(variable));

    private bool HasAnyOf(ExactPolynomial polynomial, IReadOnlyList<SolutionIndex> indices) => indices.Count > 0 && this.VariablesOf(polynomial).Any(variable => indices.Any(index => index.Variable == variable));

    private bool IsUnknown(Entity.Variable variable) => this.unknowns.Contains(variable) || parameters.Contain(variable);

    private IReadOnlyList<Entity.Variable> UnknownVariablesOf(ExactPolynomial polynomial) => [..this.VariablesOf(polynomial).Where(this.IsUnknown)];

    private IEnumerable<Entity.Variable> VariablesOf(ExactPolynomial polynomial) => polynomial.Unknowns.SelectMany(position => MathVariables.FreeIn(this.arithmetic.Ring.Unknowns[position].Expression)).Distinct();
}