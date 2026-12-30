using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.EquationSystems;
using AIStudio.Tools.PluginSystem;

using AngouriMath;
using AngouriMath.Core;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

/// <summary>
/// Computes with formulas: simplifies, expands, factors, differentiates, integrates, takes limits, solves equations and systems of them, and
/// proves that two formulas are equal.
/// </summary>
/// <remarks>
/// AngouriMath does the algebra locally, and the tool checks each answer wherever it can, by a proof or
/// numerically, see SymbolicResultCheck: a symbolic answer is only as good as the library which gave it,
/// and AngouriMath changes answers between releases. Where AngouriMath finds no closed form, the result says so
/// instead of passing the unsolved problem off as an answer. IdentityProver answers whether two expressions are
/// equal, and says only what it can prove. EquationSystemSolver solves systems of equations, since AngouriMath loses
/// solutions of them without a word.<br/><br/>
/// The arguments are checked strictly against the operation: an argument which the operation does
/// not use is refused rather than ignored, since the model meant something by it.<br/><br/>
/// Like Calculate, its result holds nothing but the expression of the model and what was computed
/// from it, so it needs no prompt injection filter, and nothing leaves AI Studio. It belongs to the
/// Mathematics collection, see MathematicsToolCollection.
/// </remarks>
public sealed class ComputeSymbolicallyTool(MathComputationService computationService, ILogger<ComputeSymbolicallyTool> logger) : IToolImplementation
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(ComputeSymbolicallyTool).Namespace, nameof(ComputeSymbolicallyTool));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ComputeSymbolicallyTool).Namespace, nameof(ComputeSymbolicallyTool));

    private const string OPERATION_ARGUMENT = "operation";
    private const string EXPRESSION_ARGUMENT = "expression";
    private const string VARIABLE_ARGUMENT = "variable";
    private const string ORDER_ARGUMENT = "order";
    private const string LOWER_BOUND_ARGUMENT = "lower_bound";
    private const string UPPER_BOUND_ARGUMENT = "upper_bound";
    private const string APPROACH_ARGUMENT = "approach";
    private const string DIRECTION_ARGUMENT = "direction";
    private const string DOMAIN_ARGUMENT = "domain";
    internal const string VARIABLES_ARGUMENT = "variables";

    private const int MAX_ORDER = 10;

    private const int MAX_ECHO_LENGTH = 40;

    /// <summary>
    /// The relative difference within which a definite integral agrees with its numerical integration,
    /// at least: a double carries no more.
    /// </summary>
    private const double MIN_QUADRATURE_TOLERANCE = 1e-12;

    /// <summary>
    /// The precision of a value which ends up as a double, such as a bound of an integral.
    /// </summary>
    private const int DOUBLE_PRECISION = 30;

    private static readonly Dictionary<string, SymbolicOperation> OPERATIONS = new(StringComparer.Ordinal)
    {
        ["simplify"] = SymbolicOperation.SIMPLIFY,
        ["expand"] = SymbolicOperation.EXPAND,
        ["factor"] = SymbolicOperation.FACTOR,
        ["differentiate"] = SymbolicOperation.DIFFERENTIATE,
        ["integrate"] = SymbolicOperation.INTEGRATE,
        ["limit"] = SymbolicOperation.LIMIT,
        ["solve"] = SymbolicOperation.SOLVE,
        ["check_identity"] = SymbolicOperation.CHECK_IDENTITY,
        ["solve_system"] = SymbolicOperation.SOLVE_SYSTEM,
    };

    private static readonly Dictionary<string, ApproachFrom> DIRECTIONS = new(StringComparer.Ordinal)
    {
        ["both"] = ApproachFrom.BothSides,
        ["left"] = ApproachFrom.Left,
        ["right"] = ApproachFrom.Right,
    };

    private static readonly Dictionary<string, Domain> DOMAINS = new(StringComparer.Ordinal)
    {
        ["real"] = Domain.Real,
        ["complex"] = Domain.Complex,
    };

    private static readonly string[] OPERATION_NAMES = [..OPERATIONS.Keys];

    private static readonly string[] DIRECTION_NAMES = [..DIRECTIONS.Keys];

    private static readonly string[] DOMAIN_NAMES = [..DOMAINS.Keys];

    /// <summary>
    /// When to use the tool. The model reads it before it loads the tool as well, see ToolDefinition.RuleBeforeLoading.
    /// </summary>
    private const string USAGE_RULE = "Use `compute_symbolically` to simplify, expand, or factor an expression, to differentiate or integrate it, to take a limit, to solve an equation or an inequality, also to rearrange a formula for one of its variables, to solve several equations together for their unknowns, linear or not, and to prove or refute that two expressions are equal. Never do the algebra yourself.";

    public string ImplementationKey => ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID;

    public ToolDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID,
        ImplementationKey = ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID,
        RuleBeforeLoading = USAGE_RULE,

        // No minimum confidence of its own: the Mathematics collection states it, see MathematicsToolCollection.
        SystemPromptInstructions = $$"""
                                   {{USAGE_RULE}}
                                   - It reads the same plain syntax as `calculate`, not LaTeX.
                                   - `result` is the answer in plain syntax, and `result_latex` the same for your reply. A `condition` says where the result holds, e.g., `not x - 1 = 0`; mention it.
                                   - When `complete` is false for an operation other than `solve_system`, the tool found no closed form, and `result` still holds the integral, the limit, or the equation. Never present it as an answer; `calculate` gives a definite integral numerically.
                                   - `verification` says how the result was checked: `proved` for all real numbers for which it has a value, `passed`, when it was only checked numerically, `failed`, or `not_possible`. Never present a result with `failed` as correct; when `issues` say where it fails and that it holds for positive values, give it with this restriction. Say when the check was `not_possible`.
                                   - Solutions may be complex; `real` tells for each one with a value. For an equation, `solve` always includes the complex ones, so it takes no `domain`. A solution with `holds_for` is one solution for every value of its index, such as n in pi / 6 + 2 * pi * n; `at_index_0` gives it for the index 0, with its decimal. `issues` say what other names in a result stand for, such as r_1 or C.
                                   - `solve_system` takes all equations as `expression`, joined by `and`, e.g., `x^2 + y^2 = 25 and x + y = 7`, and the unknowns as `variables`. Each entry of `solutions` is one solution, with the value of every unknown in `values`. A `condition` or `holds_for` within an entry belongs to this solution alone, and a `condition` next to `solutions` to all of them. Each of the `free_parameters`, such as `p_1`, stands for any number; say so.
                                   - `root_of` in the place of a value stands for all roots of this polynomial at once, since they have a long formula or none at all. `decimals` lists them as numbers, one entry for each root. Every digit is proved, so do not check them with `calculate`, but say that they are rounded. With `solve_system`, the other unknowns are written with that one, and each entry of `decimals` has the numbers of all unknowns.
                                   - A system without solutions has `complete` as `true` and an empty list of `solutions`. When `complete` is `false`, solutions, or decimals of them, can be missing, and `issues` say which. Tell the user so, and never call such a system unsolvable.
                                   - `check_identity` says in `identity` whether an equation, such as (x + 1)^2 = x^2 + 2*x + 1, holds for all values of its variables in the `domain`, wherever both sides have a value: `proved`; `proved_under_conditions`, when the proof used rules which hold only under conditions the tool cannot list; `refuted`, with a `counterexample`; or `undecided`, which means neither. Call an identity proved only when `identity` is `proved`. `numerically_equal` supports an undecided one, but does not prove it.
                                   - `calculate` compares two numbers digit by digit; `check_identity` can also prove that they are equal.
                                   """,
        Function = new()
        {
            Name = ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID,
            DescriptionForLLM = "Compute with formulas locally: simplify, expand, or factor an expression, differentiate it up to the tenth derivative, integrate it with or without bounds, take a limit, solve an equation, an inequality, or a system of equations, linear or not, or prove or refute that two expressions are equal. Each result is checked where possible, and says when no closed form was found. The roots of a polynomial which have no formula come as decimals.",
            Parameters = ToolParameterSchemaBuilder.Create()
                .RequiredEnum(OPERATION_ARGUMENT, "What to do with the expression.", OPERATION_NAMES)
                .RequiredString(EXPRESSION_ARGUMENT, $"The expression, for solve the equation or inequality, for check_identity the equation, or for solve_system all equations, joined by 'and', such as x + y = 3 and x - y = 1. {CalculateTool.SYNTAX} Example: x^2 - 5*x + 6 = 0")
                .OptionalString(VARIABLE_ARGUMENT, "For differentiate, integrate, limit, and solve: the variable to differentiate by, integrate over, approach in, or solve for, e.g., x. Leave it out when the expression has only one variable, and always for simplify, expand, factor, check_identity, and solve_system.")
                .OptionalInteger(ORDER_ARGUMENT, $"Only for differentiate: how often to differentiate, from 1 to {MAX_ORDER}. Leave it out for the first derivative.")
                .OptionalString(LOWER_BOUND_ARGUMENT, "Only for integrate: the lower bound of a definite integral, such as 0 or -oo. Give both bounds or none; leave both out for an antiderivative.")
                .OptionalString(UPPER_BOUND_ARGUMENT, "Only for integrate: the upper bound of a definite integral, such as pi or +oo.")
                .OptionalString(APPROACH_ARGUMENT, "Only for limit, and required there: the point the variable approaches, such as 0 or +oo.")
                .OptionalEnum(DIRECTION_ARGUMENT, "Only for limit: approach from both sides, from the left, or from the right. Leave it out for both sides.", DIRECTION_NAMES)
                .OptionalEnum(DOMAIN_ARGUMENT, "Only for check_identity, and required there: whether the variables stand for real or for complex numbers.", DOMAIN_NAMES)
                .OptionalStringArray(VARIABLES_ARGUMENT, "Only for solve_system, and required there: the unknowns to solve for, e.g., [\"x\", \"y\"]. All other variables of the equations count as given.")
                .Build(),
        },
    };

    public string Icon => AppIcons.TOOL_SYMBOLIC_MATH;

    // Everything is computed locally:
    public ToolOutboundData OutboundData => ToolOutboundData.NONE;

    public IReadOnlySet<string> SensitiveTraceArgumentNames => new HashSet<string>(StringComparer.Ordinal);

    public string GetDisplayName() => TB("Compute Symbolically");

    public string GetDescription() => TA("Lets the AI work with formulas: simplify and factor them, differentiate and integrate them, take limits, solve equations and systems of equations, and prove that two formulas are equal. Every result is checked where possible, right on your computer.");

    /// <inheritdoc />
    /// <remarks>
    /// Shows the expression as the model wrote it: reading it as mathematics takes the computation service, which
    /// no confirmation should wait for.
    /// </remarks>
    public ValueTask<ToolCallDescription?> DescribeCallAsync(JsonElement arguments, ToolCallDescriptionContext context, CancellationToken token = default) => ValueTask.FromResult<ToolCallDescription?>(DescribeRequest(ReadRequest(arguments)));

    /// <summary>
    /// Says what a computation is about to do, for the user who confirms it.
    /// </summary>
    /// <param name="request">The computation, as ReadRequest read it.</param>
    internal static ToolCallDescription DescribeRequest(SymbolicRequest request)
    {
        var expression = ToolCallValue.Of(request.Expression);
        var variable = request.Variable is { } name ? ToolCallValue.Of(name) : null;
        List<ToolCallSentence> sentences =
        [
            request.Operation switch
            {
                SymbolicOperation.SIMPLIFY => new(TB("The AI wants to simplify '{0}'."), [expression]),
                SymbolicOperation.EXPAND => new(TB("The AI wants to expand '{0}'."), [expression]),
                SymbolicOperation.FACTOR => new(TB("The AI wants to factor '{0}'."), [expression]),
                SymbolicOperation.DIFFERENTIATE when variable is not null => new(TB("The AI wants to differentiate '{0}' with respect to '{1}'."), [expression, variable]),
                SymbolicOperation.DIFFERENTIATE => new(TB("The AI wants to differentiate '{0}' with respect to its only variable."), [expression]),
                SymbolicOperation.INTEGRATE when variable is not null => new(TB("The AI wants to integrate '{0}' with respect to '{1}'."), [expression, variable]),
                SymbolicOperation.INTEGRATE => new(TB("The AI wants to integrate '{0}' with respect to its only variable."), [expression]),
                SymbolicOperation.LIMIT when variable is not null => new(TB("The AI wants the limit of '{0}' as '{1}' approaches '{2}'."), [expression, variable, ToolCallValue.Of(request.Approach ?? string.Empty)]),
                SymbolicOperation.LIMIT => new(TB("The AI wants the limit of '{0}' as its only variable approaches '{1}'."), [expression, ToolCallValue.Of(request.Approach ?? string.Empty)]),
                SymbolicOperation.SOLVE when variable is not null => new(TB("The AI wants to solve '{0}' for '{1}'."), [expression, variable]),
                SymbolicOperation.SOLVE => new(TB("The AI wants to solve '{0}' for its only variable."), [expression]),
                SymbolicOperation.SOLVE_SYSTEM => new(TB("The AI wants to solve the system of equations '{0}' for '{1}'."), [expression, ToolCallValue.Of(string.Join(", ", request.Variables))]),
                _ when request.Domain is Domain.Complex => new(TB("The AI wants to prove or refute '{0}' for all complex numbers."), [expression]),
                _ => new ToolCallSentence(TB("The AI wants to prove or refute '{0}' for all real numbers."), [expression]),
            }
        ];

        if (request.Operation is SymbolicOperation.DIFFERENTIATE && request.Order > 1)
            sentences.Add(new(TB("The AI wants the derivative of order {0}."), [ToolCallValue.Of(request.Order)]));

        if (request.Operation is SymbolicOperation.INTEGRATE)
            sentences.Add(request is { LowerBound: { } lowerBound, UpperBound: { } upperBound }
                ? new(TB("The integral is to run from '{0}' to '{1}'."), [ToolCallValue.Of(lowerBound), ToolCallValue.Of(upperBound)])
                : new(TB("The AI wants an antiderivative, without bounds.")));

        if (request.Operation is SymbolicOperation.LIMIT && request.Direction is ApproachFrom.Left)
            sentences.Add(new(TB("The variable is to approach the point from the left, from smaller values.")));

        if (request.Operation is SymbolicOperation.LIMIT && request.Direction is ApproachFrom.Right)
            sentences.Add(new(TB("The variable is to approach the point from the right, from larger values.")));

        return new(sentences);
    }

    public async Task<ToolExecutionResult> ExecuteAsync(JsonElement arguments, ToolExecutionContext context, CancellationToken token = default)
    {
        var request = ReadRequest(arguments);
        var result = await computationService.ComputeAsync(budget => Compute(request, logger, budget), token);
        return new ToolExecutionResult { JsonContent = result };
    }

    /// <summary>
    /// Reads the arguments, and refuses each one which the operation does not use.
    /// </summary>
    internal static SymbolicRequest ReadRequest(JsonElement arguments)
    {
        var operationName = ToolArgumentReader.ReadRequiredString(arguments, OPERATION_ARGUMENT);
        if (!OPERATIONS.TryGetValue(operationName, out var operation))
            throw new ArgumentException($"Argument '{OPERATION_ARGUMENT}' must be one of {string.Join(", ", OPERATION_NAMES)}, but was '{operationName.Shorten(MAX_ECHO_LENGTH)}'.");

        var expression = ToolArgumentReader.ReadRequiredString(arguments, EXPRESSION_ARGUMENT);
        var variable = ToolArgumentReader.ReadOptionalString(arguments, VARIABLE_ARGUMENT, "to take the only variable of the expression");
        var order = ToolArgumentReader.ReadOptionalPositiveInt(arguments, ORDER_ARGUMENT, "for the first derivative");
        var lowerBound = ToolArgumentReader.ReadOptionalString(arguments, LOWER_BOUND_ARGUMENT, "together with the upper bound for an antiderivative");
        var upperBound = ToolArgumentReader.ReadOptionalString(arguments, UPPER_BOUND_ARGUMENT, "together with the lower bound for an antiderivative");
        var approach = ToolArgumentReader.ReadOptionalString(arguments, APPROACH_ARGUMENT, "for any operation but limit");
        var direction = ToolArgumentReader.ReadOptionalChoice(arguments, DIRECTION_ARGUMENT, DIRECTION_NAMES, "to approach from both sides");
        var domain = ToolArgumentReader.ReadOptionalChoice(arguments, DOMAIN_ARGUMENT, DOMAIN_NAMES, "for any operation but check_identity");

        // Models which pass a list for every argument mean none by an empty one:
        var variables = ExpressionLists.ReadOptionalNames(arguments, VARIABLES_ARGUMENT, "for any operation but solve_system") is { Count: > 0 } names ? names : null;

        var given = new OperationArguments(operationName);
        given.RefuseUnused(VARIABLE_ARGUMENT, variable, operation is SymbolicOperation.DIFFERENTIATE or SymbolicOperation.INTEGRATE or SymbolicOperation.LIMIT or SymbolicOperation.SOLVE);
        if (variable is "")
            throw new ArgumentException($"Argument '{VARIABLE_ARGUMENT}' must name a variable, such as x, but was empty. Leave it out to take the only variable of the expression.");

        given.RefuseUnused(ORDER_ARGUMENT, order, operation is SymbolicOperation.DIFFERENTIATE);
        if (order > MAX_ORDER)
            throw new ArgumentException($"Argument '{ORDER_ARGUMENT}' must be at most {MAX_ORDER}, but was {order}. Leave it out for the first derivative.");

        given.RefuseUnused(LOWER_BOUND_ARGUMENT, lowerBound, operation is SymbolicOperation.INTEGRATE);
        given.RefuseUnused(UPPER_BOUND_ARGUMENT, upperBound, operation is SymbolicOperation.INTEGRATE);
        if ((lowerBound is null) != (upperBound is null))
            throw new ArgumentException($"Argument '{(lowerBound is null ? UPPER_BOUND_ARGUMENT : LOWER_BOUND_ARGUMENT)}' needs argument '{(lowerBound is null ? LOWER_BOUND_ARGUMENT : UPPER_BOUND_ARGUMENT)}' as well, since a definite integral has two bounds. Leave both out for an antiderivative.");

        given.RefuseUnused(APPROACH_ARGUMENT, approach, operation is SymbolicOperation.LIMIT);
        given.Require(APPROACH_ARGUMENT, approach, operation is SymbolicOperation.LIMIT, "it names the point the variable approaches, such as 0 or +oo");
        given.RefuseUnused(DIRECTION_ARGUMENT, direction, operation is SymbolicOperation.LIMIT);
        given.RefuseUnused(DOMAIN_ARGUMENT, domain, operation is SymbolicOperation.CHECK_IDENTITY);
        given.Require(DOMAIN_ARGUMENT, domain, operation is SymbolicOperation.CHECK_IDENTITY, "it says whether the variables stand for real or for complex numbers");
        given.RefuseUnused(VARIABLES_ARGUMENT, variables, operation is SymbolicOperation.SOLVE_SYSTEM);
        given.Require(VARIABLES_ARGUMENT, variables, operation is SymbolicOperation.SOLVE_SYSTEM, "it names the unknowns, such as [\"x\", \"y\"]");
        return new(operation, expression, variable, order ?? 1, lowerBound, upperBound, approach, direction is null ? ApproachFrom.BothSides : DIRECTIONS[direction], domain is null ? null : DOMAINS[domain]) { Variables = variables ?? [] };
    }

    /// <summary>
    /// Carries out the operation and writes the result for the model.
    /// </summary>
    /// <param name="request">The computation, as ReadRequest read it.</param>
    /// <param name="logger">Hears about proofs which contradict the values of the expressions.</param>
    /// <param name="token">The cancellation token of the computation.</param>
    /// <returns>The result as JSON.</returns>
    internal static JsonObject Compute(SymbolicRequest request, ILogger logger, CancellationToken token)
    {
        if (request.Operation is SymbolicOperation.SOLVE_SYSTEM)
            return SolveSystem(request, logger, token);

        var expression = MathExpressionReader.Read(request.Expression, EXPRESSION_ARGUMENT);
        MathGuards.CheckExactSize(expression);
        MathGuards.CheckExpansion(expression);
        if (request.Operation is SymbolicOperation.CHECK_IDENTITY)
        {
            if (expression is not Entity.Equalsf { Left: not Entity.Statement, Right: not Entity.Statement })
                throw new MathComputationException($"Argument '{EXPRESSION_ARGUMENT}' is not a single equation, such as (x + 1)^2 = x^2 + 2*x + 1, which the operation 'check_identity' takes.");
        }
        else if (expression is Entity.Statement && request.Operation is not SymbolicOperation.SOLVE)
            throw new MathComputationException($"Argument '{EXPRESSION_ARGUMENT}' is a statement, such as an equation or a comparison, which only the operations 'solve', 'check_identity', and 'solve_system' take.");

        var json = new JsonObject
        {
            ["operation"] = NameOf(request.Operation),
            ["expression"] = MathFormatting.ToText(expression, "The expression as read"),
            ["latex"] = MathFormatting.ToLatex(expression, "The LaTeX of the expression"),
        };

        var issues = new List<string>();
        var check = new SymbolicResultCheck(Domain.Real, issues, logger);
        switch (request.Operation)
        {
            case SymbolicOperation.SIMPLIFY:
                Transformed(json, issues, check, expression, expression.Simplify(), "The tool found nothing to simplify.");
                break;

            case SymbolicOperation.EXPAND:
                Transformed(json, issues, check, expression, expression.Expand(), "The tool left the expression as it is, e.g., since its expansion would have more than 2,000 terms.");
                break;

            case SymbolicOperation.FACTOR:
                Transformed(json, issues, check, expression, expression.Factorize(), "The tool found no factorization.");
                break;

            case SymbolicOperation.DIFFERENTIATE:
                Differentiate(json, issues, expression, VariableOf(request, expression, "differentiate by"), request.Order);
                break;

            case SymbolicOperation.INTEGRATE:
                Integrate(json, issues, check, expression, VariableOf(request, expression, "integrate over"), request);
                break;

            case SymbolicOperation.LIMIT:
                Limit(json, issues, expression, VariableOf(request, expression, "take the limit in"), request);
                break;

            case SymbolicOperation.SOLVE:
                Solve(json, issues, check, expression, VariableOf(request, expression, "solve for"), logger, token);
                break;

            case SymbolicOperation.CHECK_IDENTITY:
                CheckIdentity(json, issues, (Entity.Equalsf)expression, request.Domain ?? Domain.Real, logger);
                break;
        }

        AddIssues(json, issues);
        return json;
    }

    /// <summary>
    /// Solves a system of equations, whose expression holds more than one equation and is therefore read in another way.
    /// </summary>
    private static JsonObject SolveSystem(SymbolicRequest request, ILogger logger, CancellationToken token)
    {
        var system = EquationSystemReader.Read(request.Expression, EXPRESSION_ARGUMENT, request.Variables, VARIABLES_ARGUMENT);
        var issues = new List<string>();
        var solutions = new EquationSystemSolver(system, issues, logger, token).Solve();
        var json = new JsonObject { ["operation"] = NameOf(request.Operation) };
        new EquationSystemAnswer(system, solutions, issues).AddTo(json);
        AddIssues(json, issues);
        return json;
    }

    private static string NameOf(SymbolicOperation operation) => OPERATIONS.First(pair => pair.Value == operation).Key;

    private static void AddIssues(JsonObject json, List<string> issues)
    {
        if (issues.Count > 0)
            json["issues"] = new JsonArray([..issues.Select(issue => JsonValue.Create(issue))]);
    }

    /// <summary>
    /// The variable of the operation: the one the model named, or else the only one of the expression.
    /// </summary>
    private static Entity.Variable VariableOf(SymbolicRequest request, Entity expression, string verb)
    {
        if (request.Variable is not null)
        {
            var named = MathExpressionReader.Read(request.Variable, VARIABLE_ARGUMENT);
            if (named is not Entity.Variable variable || named is Entity.Constant)
                throw new MathComputationException($"Argument '{VARIABLE_ARGUMENT}' must name a variable, such as x, but was '{request.Variable.Shorten(MAX_ECHO_LENGTH)}'.");

            return variable;
        }

        var variables = MathVariables.FreeIn(expression);
        return variables.Count switch
        {
            1 => variables[0],
            0 => throw new MathComputationException($"Argument '{EXPRESSION_ARGUMENT}' has no variable to {verb}."),
            _ => throw new MathComputationException($"Argument '{EXPRESSION_ARGUMENT}' has the variables {string.Join(", ", variables.Select(variable => variable.Name))}, so argument '{VARIABLE_ARGUMENT}' has to say which one to {verb}."),
        };
    }

    private static void Transformed(JsonObject json, List<string> issues, SymbolicResultCheck check, Entity expression, Entity result, string unchanged)
    {
        if (result.Equals(expression))
            issues.Add(unchanged);

        Result(json, issues, expression, result);
        json["complete"] = true;
        json["verification"] = check.IsEqual(expression, result).ResultName;
    }

    private static void Differentiate(JsonObject json, List<string> issues, Entity expression, Entity.Variable variable, int order)
    {
        // One order at a time, so each step is checked against the one before:
        var derivative = expression;
        var outcome = SymbolicVerification.PASSED;
        for (var step = 0; step < order; step++)
        {
            var next = derivative.Differentiate(variable).Simplify();
            outcome = SymbolicResultCheck.Combined(outcome, SymbolicResultCheck.Of(NumericCheck.IsDerivativeOf(next, derivative, variable)));
            derivative = next;
        }

        json["variable"] = variable.Name;
        json["order"] = order;
        Result(json, issues, expression, derivative);
        json["complete"] = true;
        json["verification"] = outcome.ResultName;
    }

    private static void Integrate(JsonObject json, List<string> issues, SymbolicResultCheck check, Entity expression, Entity.Variable variable, SymbolicRequest request)
    {
        json["variable"] = variable.Name;
        if (request.LowerBound is null || request.UpperBound is null)
        {
            var antiderivative = expression.Integrate(variable);
            var complete = !Contains<Entity.Integralf>(antiderivative);
            Result(json, issues, expression, antiderivative);
            json["complete"] = complete;
            json["verification"] = (complete ? check.IsAntiderivative(antiderivative, expression, variable) : SymbolicVerification.NOT_POSSIBLE).ResultName;
            if (!complete)
                issues.Add("The tool found no antiderivative in closed form.");

            return;
        }

        var lower = MathExpressionReader.Read(request.LowerBound, LOWER_BOUND_ARGUMENT);
        var upper = MathExpressionReader.Read(request.UpperBound, UPPER_BOUND_ARGUMENT);
        MathGuards.CheckExactSize(lower);
        MathGuards.CheckExactSize(upper);
        json["lower_bound"] = MathFormatting.ToText(lower, "The lower bound");
        json["upper_bound"] = MathFormatting.ToText(upper, "The upper bound");

        var integral = MathS.Integral(expression, variable, lower, upper).InnerSimplified.Simplify();
        var closed = !Contains<Entity.Integralf>(integral);
        Result(json, issues, expression, integral);
        json["complete"] = closed;
        if (!closed)
            issues.Add("The tool found no closed form for this integral.");
        else if (IsNaN(integral))
            issues.Add("The result is NaN: the integral has no value, e.g., since it diverges across a pole.");

        json["verification"] = (closed ? SymbolicResultCheck.Of(CheckByQuadrature(integral, expression, variable, lower, upper)) : SymbolicVerification.NOT_POSSIBLE).ResultName;
    }

    /// <summary>
    /// Compares the value of a definite integral with its numerical integration, where both are numbers.
    /// </summary>
    private static NumericCheckOutcome CheckByQuadrature(Entity integral, Entity integrand, Entity.Variable variable, Entity lower, Entity upper)
    {
        if (MathVariables.FreeIn(integrand).Any(free => free != variable) || MathVariables.HasAny(lower) || MathVariables.HasAny(upper) || MathVariables.HasAny(integral))
            return NumericCheckOutcome.NOT_POSSIBLE;

        try
        {
            var value = NumericEvaluator.EvaluateAt(integral, DOUBLE_PRECISION);
            if (!value.ImaginaryPart.EDecimal.IsZero)
                return NumericCheckOutcome.NOT_POSSIBLE;

            var exact = value.RealPart.EDecimal.ToDouble();
            var numeric = DoubleExponentialQuadrature.Integrate(integrand.Compile<double, double>(variable), BoundOf(lower), BoundOf(upper));
            if (numeric.Status is not QuadratureStatus.CONVERGED || !double.IsFinite(exact))
                return NumericCheckOutcome.NOT_POSSIBLE;

            var tolerance = Math.Max(10 * numeric.EstimatedError, MIN_QUADRATURE_TOLERANCE * Math.Max(1, Math.Abs(exact)));
            return Math.Abs(exact - numeric.Value) <= tolerance ? NumericCheckOutcome.PASSED : NumericCheckOutcome.FAILED;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return NumericCheckOutcome.NOT_POSSIBLE;
        }
    }

    private static double BoundOf(Entity bound)
    {
        var value = NumericEvaluator.EvaluateAt(bound, DOUBLE_PRECISION).RealPart.EDecimal;
        if (value.IsInfinity())
            return value.IsNegative ? double.NegativeInfinity : double.PositiveInfinity;

        return value.ToDouble();
    }

    private static void Limit(JsonObject json, List<string> issues, Entity expression, Entity.Variable variable, SymbolicRequest request)
    {
        var approach = MathExpressionReader.Read(request.Approach!, APPROACH_ARGUMENT);
        MathGuards.CheckExactSize(approach);
        var limit = expression.Limit(variable, approach, request.Direction);
        var complete = !Contains<Entity.Limitf>(limit);

        json["variable"] = variable.Name;
        json["approach"] = MathFormatting.ToText(approach, "The point approached");
        json["direction"] = DIRECTIONS.First(pair => pair.Value == request.Direction).Key;
        Result(json, issues, expression, limit);
        json["complete"] = complete;
        json["verification"] = SymbolicVerification.NOT_POSSIBLE.ResultName;
        if (!complete)
            issues.Add("The tool could not determine this limit.");
        else if (IsNaN(limit))
            issues.Add("The result is NaN, which the tool gives where the limit does not exist, e.g., where the one-sided limits differ.");
    }

    /// <summary>
    /// Solves an equation or an inequality for a variable.
    /// </summary>
    /// <remarks>
    /// With functions of the variable, AngouriMath loses solutions without a word, see SingleEquationSolver. So it only gets those equations which
    /// the solver for systems of equations cannot decide, and then the answer says that there may be further solutions, or gives none.<br/><br/>
    /// Without functions, AngouriMath comes first, except for some fractions, which it takes too long for. Only when it finds no closed form, the
    /// other solver gives the decimals of the roots, or the answer stays as it is, e.g., for a polynomial with further variables.
    /// </remarks>
    private static void Solve(JsonObject json, List<string> issues, SymbolicResultCheck check, Entity expression, Entity.Variable variable, ILogger logger, CancellationToken token)
    {
        var statement = expression;
        if (expression is not Entity.Statement)
        {
            statement = new Entity.Equalsf(expression, 0);
            issues.Add("The expression has no '=', so it was solved for expression = 0.");
        }

        json["variable"] = variable.Name;
        var solver = statement is Entity.Equalsf equation ? SingleEquationSolver.For(equation, variable, logger, token) : null;
        if (solver?.SolveFirst(issues) is { } solutions)
        {
            Solutions(json, issues, variable, solutions);
            return;
        }

        var found = statement.Solve(variable);
        if (solver is { HasFunctions: false } && MathSolutions.HasUnsolvedPart(found) && solver.Solve(issues) is { } solutionsWithRoots)
        {
            Solutions(json, issues, variable, solutionsWithRoots);
            return;
        }

        var members = solver is { HasFunctions: true } ? MathSolutions.MembersOf(found) : null;
        Solutions(json, issues, check, expression, statement, variable, members is { Count: 0 } ? new Entity.Set.ConditionalSet(variable, statement) : found);
        if (members is { Count: > 0 })
            issues.Add("The tool cannot tell whether the equation has further solutions.");
    }

    /// <summary>
    /// Writes all solutions of an equation which the solver for systems of equations found.
    /// </summary>
    private static void Solutions(JsonObject json, List<string> issues, Entity.Variable variable, SystemSolutions solutions)
    {
        SolutionMember[] members = [..solutions.Solutions.Where(solution => solution.Roots is null).Select(solution => new SolutionMember(solution.Condition is null ? solution.Values[0] : new Entity.Providedf(solution.Values[0], solution.Condition), solution.Indices))];
        SystemSolution[] roots = [..solutions.Solutions.Where(solution => solution.Roots is not null)];
        var set = roots.Aggregate(MathSolutions.SetOf(members), (all, solution) => MathSolutions.WithRoots(all, variable, solution.Roots!.Polynomial, solution.Condition));
        json["result"] = MathFormatting.ToText(set, "The set of solutions");
        json["result_latex"] = MathFormatting.ToLatex(set, "The LaTeX of the solutions");
        if (solutions.Condition is not null)
            json["condition"] = MathFormatting.ToText(solutions.Condition, "The condition of the solutions");

        json["complete"] = true;
        json["solutions"] = new JsonArray([..members.Select(SolutionWriter.Write), ..roots.Select(solution => SolutionWriter.WriteRoots(solution.Roots!, solution.Condition))]);
        json["verification"] = solutions.Verification.ResultName;
        issues.AddRange(solutions.FreeParameters.Select(parameter => $"{parameter} stands for any number."));
        if (solutions.Solutions.Count == 0)
            issues.Add("There is no solution.");
    }

    /// <summary>
    /// Says whether both sides of an equation are equal for all values of the variables.
    /// </summary>
    /// <remarks>
    /// Every answer keeps to what is known: the condition says where both sides have a value, a proof by rules with
    /// conditions is named as such, and values which agree support an undecided equation without proving it.
    /// </remarks>
    private static void CheckIdentity(JsonObject json, List<string> issues, Entity.Equalsf equation, Domain domain, ILogger logger)
    {
        var proof = new IdentityProver(domain, true, logger).Prove(equation.Left, equation.Right);
        json["domain"] = DOMAINS.First(pair => pair.Value == domain).Key;
        json["identity"] = proof.Verdict switch
        {
            IdentityVerdict.PROVED => "proved",
            IdentityVerdict.PROVED_UNDER_CONDITIONS => "proved_under_conditions",
            IdentityVerdict.REFUTED => "refuted",
            _ => "undecided",
        };

        if (proof.Counterexample is { } counterexample)
        {
            Counterexample(json, counterexample);
            return;
        }

        switch (IdentityPoints.ConditionOf(equation.Left, equation.Right, domain))
        {
            case null:
                issues.Add("The tool cannot tell where both sides have a value.");
                break;

            case Entity.Boolean condition when condition.Equals(Entity.Boolean.False):
                issues.Add("There is no point at which both sides have a value.");
                break;

            case { } condition when !condition.Equals(Entity.Boolean.True):
                json["condition"] = MathFormatting.ToText(condition, "The condition of the identity");
                break;
        }

        if (proof.Verdict is IdentityVerdict.PROVED_UNDER_CONDITIONS)
            issues.Add("The proof used rules which hold only under conditions, e.g., for positive numbers, and the tool cannot list these conditions.");

        if (proof.Verdict is not IdentityVerdict.UNDECIDED)
            return;

        if (proof.IsNumericallyEqual)
            json["numerically_equal"] = true;

        issues.Add(proof.IsNumericallyEqual
            ? "The tool found neither a proof nor a counterexample. Both sides agree wherever it compared their values."
            : "The tool found neither a proof nor a counterexample, and could not compare the values of both sides either.");
    }

    /// <summary>
    /// Writes a point at which two expressions differ, with the value of each of them there.
    /// </summary>
    private static void Counterexample(JsonObject json, IdentityCounterexample counterexample)
    {
        // Without variables, the values alone are the counterexample:
        if (counterexample.Point.Count > 0)
            json["counterexample"] = new JsonObject(counterexample.Point.Select(pair => KeyValuePair.Create<string, JsonNode?>(pair.Key.Name, MathFormatting.ToText(pair.Value, "A value of the counterexample"))));

        json["left"] = MathFormatting.FormatNumber(counterexample.Left, counterexample.Digits);
        json["right"] = MathFormatting.FormatNumber(counterexample.Right, counterexample.Digits);
    }

    /// <summary>
    /// Writes the solutions of a statement, and checks each one by inserting it.
    /// </summary>
    /// <remarks>
    /// A family of solutions, such as union({ pi / 6 + 2 * pi * n }, n in ZZ), holds one solution for every value of
    /// its index, see MathSolutions. Each of its members says so in holds_for, and gives the solution for the index 0
    /// with its decimal, since that is the one a model asks for most, as in the time a sum takes to double.
    /// </remarks>
    /// <param name="json">The result for the model.</param>
    /// <param name="issues">The issues of the result.</param>
    /// <param name="check">Checks the solutions.</param>
    /// <param name="expression">The expression as the model wrote it.</param>
    /// <param name="statement">The statement which was solved.</param>
    /// <param name="variable">The variable it was solved for.</param>
    /// <param name="solutions">The set of solutions.</param>
    internal static void Solutions(JsonObject json, List<string> issues, SymbolicResultCheck check, Entity expression, Entity statement, Entity.Variable variable, Entity solutions)
    {
        json["result"] = MathFormatting.ToText(solutions, "The set of solutions");
        json["result_latex"] = MathFormatting.ToLatex(solutions, "The LaTeX of the solutions");
        ExplainParameters(issues, expression, solutions);

        if (MathSolutions.HasUnsolvedPart(solutions))
        {
            json["complete"] = false;
            json["verification"] = SymbolicVerification.NOT_POSSIBLE.ResultName;
            issues.Add("The tool found no solution in closed form; the result restates the equation as a set.");
            return;
        }

        json["complete"] = true;
        var members = MathSolutions.MembersOf(solutions);
        if (members is null)
        {
            json["verification"] = SymbolicVerification.NOT_POSSIBLE.ResultName;
            return;
        }

        var outcome = members.Count == 0 || statement is not Entity.Equalsf ? SymbolicVerification.NOT_POSSIBLE : SymbolicVerification.PROVED;
        var list = new JsonArray();
        foreach (var member in members)
        {
            list.Add(SolutionWriter.Write(member));
            if (statement is Entity.Equalsf equation)
                outcome = SymbolicResultCheck.Combined(outcome, check.IsSolution(equation, variable, member, list.Count));
        }

        json["solutions"] = list;
        json["verification"] = outcome.ResultName;
        if (members.Count == 0)
            issues.Add("There is no solution.");
    }

    /// <summary>
    /// Writes a result, with its condition apart when AngouriMath states one.
    /// </summary>
    private static void Result(JsonObject json, List<string> issues, Entity expression, Entity result)
    {
        if (result is Entity.Providedf provided)
        {
            json["result"] = MathFormatting.ToText(provided.Expression, "The result");
            json["result_latex"] = MathFormatting.ToLatex(provided.Expression, "The LaTeX of the result");
            json["condition"] = MathFormatting.ToText(provided.Predicate, "The condition of the result");
        }
        else
        {
            json["result"] = MathFormatting.ToText(result, "The result");
            json["result_latex"] = MathFormatting.ToLatex(result, "The LaTeX of the result");
        }

        ExplainParameters(issues, expression, result);
    }

    /// <summary>
    /// Says what the names mean which AngouriMath brought into the result, such as C for the constant of integration.
    /// </summary>
    private static void ExplainParameters(List<string> issues, Entity expression, Entity result)
    {
        var original = MathVariables.FreeIn(expression).Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var variable in MathVariables.FreeIn(result).Where(variable => !original.Contains(variable.Name)))
        {
            if (variable.Name.StartsWith("r_", StringComparison.Ordinal))
                issues.Add($"{variable.Name} stands for any real number.");
            else if (variable.Name == "C" || variable.Name.StartsWith("C_", StringComparison.Ordinal))
                issues.Add($"{variable.Name} stands for any constant.");
        }
    }

    private static bool Contains<TNode>(Entity expression) where TNode : Entity => expression.Nodes.Any(node => node is TNode);

    private static bool IsNaN(Entity expression) => expression is Entity.Number.Complex number && (number.RealPart.EDecimal.IsNaN() || number.ImaginaryPart.EDecimal.IsNaN());
}