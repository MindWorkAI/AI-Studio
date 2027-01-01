using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Rust;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.TrimSmokeTest;

/// <summary>
/// Lets the Mathematics tools compute what their tests compute, because AngouriMath is marked as trimmable.
/// </summary>
/// <remarks>
/// The trimmer therefore removes every part of AngouriMath which nothing but reflection reaches, and
/// Trimming.props suppresses the warnings which would name such a part. Each check takes another part of it:
/// the parser, exact and precise arithmetic, LaTeX, Compile for the numerical integration, and the symbolic
/// operations together with their numerical check, and the matrices and systems, for which it factors and simplifies.
/// The runtime is not there, so of a numerical computation, only its entries and its answer are checked. The expected
/// values are those of the tests in app/Tests/Tools/Mathematics, which run untrimmed.
/// </remarks>
public static class MathematicsChecks
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    /// <summary>
    /// Returns a description of every computation which fails or gives another result than untrimmed.
    /// </summary>
    /// <returns>One line per failure, naming the computation and what went wrong.</returns>
    public static IReadOnlyList<string> FindFailures()
    {
        var failures = new List<string>();

        //
        // The parser, exact arithmetic, the decimal expansion, and LaTeX:
        //
        Expect(failures, "calculate 547 / 57576", Calculation("547 / 57576", 20), new()
        {
            ["exact"] = "547/57576",
            ["exact_latex"] = @"\frac{547}{57576}",
            ["decimal"] = "0.0095004863137418368765",
        });

        //
        // Arithmetic with many digits, which takes the guard digits:
        //
        Expect(failures, "calculate pi^4/15 to 60 digits", Calculation("pi^4/15", 60), new()
        {
            ["decimal"] = "6.49393940226682914909602217924700741664850571151236144609786",
            ["digits"] = "60",
        });

        //
        // Divisors, multiples, and a sum in closed form:
        //
        Expect(failures, "calculate gcd, lcm, and a sum", Calculation("gcd(12, 18) + lcm(4, 6) + sum(k^2, k, 1, 100)", 20), new()
        {
            ["exact"] = "338368",
        });

        //
        // A tiny value, which AngouriMath's downcasting would turn into 0, and one evaluated without it:
        //
        Expect(failures, "calculate the energy of a photon of 500 nm", Calculation("6.62607015e-34 * 299792458 / 500e-9", 20), new()
        {
            ["decimal"] = "3.9728917142978574e-19",
            ["digits"] = "20",
        });

        Expect(failures, "calculate e^(-100) * pi", Calculation("e^(-100) * pi", 20), new()
        {
            ["decimal"] = "1.1686963357062938093e-43",
        });

        //
        // The numerical integration, whose integrand AngouriMath compiles:
        //
        Expect(failures, "check the integral of x^3/(e^x-1) from 0 to infinity", Calculation("integral(x^3/(e^x-1), x, 0, +oo) = pi^4/15", 20), new()
        {
            ["numerically_equal"] = "true",
            ["left/approximate"] = "true",
            ["right/expression"] = "pi ^ 4 / 15",
        });

        //
        // The special functions which solving, integrating, and differentiating return, evaluated and compiled:
        //
        Expect(failures, "calculate lambertw(0, 2) + polygamma(1, 1) + gamma(2, 1)", Calculation("lambertw(0, 2) + polygamma(1, 1) + gamma(2, 1)", 20), new()
        {
            ["decimal"] = "3.233298451204836571",
            ["digits"] = "20",
        });

        Expect(failures, "check the integral of lambertw(0, x) + polygamma(1, x) from 1 to 2", Calculation("integral(lambertw(0, x) + polygamma(1, x), x, 1, 2) = 2*(lambertw(2) - 1 + 1/lambertw(2)) - (lambertw(1) - 1 + 1/lambertw(1)) + 1", 20), new()
        {
            ["numerically_equal"] = "true",
            ["left/approximate"] = "true",
        });

        //
        // The symbolic operations, each with its check by a proof or by numbers:
        //
        Expect(failures, "simplify (x^2 - 1)/(x - 1)", Symbolic(SymbolicOperation.SIMPLIFY, "(x^2 - 1)/(x - 1)"), new()
        {
            ["result"] = "x + 1",
            ["condition"] = "not x - 1 = 0",
            ["verification"] = "proved",
        });

        Expect(failures, "expand (x + 1)^3", Symbolic(SymbolicOperation.EXPAND, "(x + 1)^3"), new()
        {
            ["result"] = "1 + 3 * x + 3 * x ^ 2 + x ^ 3",
            ["verification"] = "proved",
        });

        Expect(failures, "factor x^4 - 1", Symbolic(SymbolicOperation.FACTOR, "x^4 - 1"), new()
        {
            ["result"] = "(x + 1) * (x - 1) * (x ^ 2 + 1)",
            ["verification"] = "proved",
        });

        Expect(failures, "differentiate x^2*sin(x)", Symbolic(SymbolicOperation.DIFFERENTIATE, "x^2*sin(x)"), new()
        {
            ["result"] = "x ^ 2 * cos(x) + 2 * x * sin(x)",
            ["verification"] = "passed",
        });

        Expect(failures, "integrate x^2", Symbolic(SymbolicOperation.INTEGRATE, "x^2"), new()
        {
            ["result"] = "x ^ 3 / 3 + C",
            ["verification"] = "proved",
        });

        Expect(failures, "integrate 1/(1 + x^2) from 0 to infinity", Symbolic(SymbolicOperation.INTEGRATE, "1/(1 + x^2)", lowerBound: "0", upperBound: "+oo"), new()
        {
            ["result"] = "pi / 2",
            ["verification"] = "passed",
        });

        Expect(failures, "take the limit of sin(x)/x at 0", Symbolic(SymbolicOperation.LIMIT, "sin(x)/x", approach: "0"), new()
        {
            ["result"] = "1",
        });

        Expect(failures, "solve x^2 - 5*x + 6 = 0", Symbolic(SymbolicOperation.SOLVE, "x^2 - 5*x + 6 = 0"), new()
        {
            ["solutions/0/value"] = "2",
            ["solutions/1/value"] = "3",
            ["verification"] = "proved",
        });

        //
        // A family of solutions, which takes the membership of its index set:
        //
        Expect(failures, "solve 2^x = 5", Symbolic(SymbolicOperation.SOLVE, "2^x = 5"), new()
        {
            ["solutions/0/holds_for"] = "every integer n",
            ["solutions/0/at_index_0/decimal"] = "2.32192809488736",
            ["verification"] = "passed",
        });

        //
        // Each way to prove an identity: exactly, by the rules of AngouriMath, and by simplifying the difference; and a refutation:
        //
        Expect(failures, "prove (x + 1)^2 = x^2 + 2*x + 1", Symbolic(SymbolicOperation.CHECK_IDENTITY, "(x + 1)^2 = x^2 + 2*x + 1", domain: Domain.Real), new()
        {
            ["identity"] = "proved",
        });

        Expect(failures, "prove sin(x)^2 + cos(x)^2 = 1", Symbolic(SymbolicOperation.CHECK_IDENTITY, "sin(x)^2 + cos(x)^2 = 1", domain: Domain.Complex), new()
        {
            ["identity"] = "proved",
        });

        Expect(failures, "prove e^(x + y) = e^x * e^y", Symbolic(SymbolicOperation.CHECK_IDENTITY, "e^(x + y) = e^x * e^y", domain: Domain.Real), new()
        {
            ["identity"] = "proved_under_conditions",
        });

        Expect(failures, "prove 1 + tan(x)^2 = 1/cos(x)^2", Symbolic(SymbolicOperation.CHECK_IDENTITY, "1 + tan(x)^2 = 1/cos(x)^2", domain: Domain.Real), new()
        {
            ["identity"] = "proved_under_conditions",
            ["condition"] = "not cos(x) = 0 and not cos(x) ^ 2 = 0",
        });

        Expect(failures, "refute sqrt(x^2) = x", Symbolic(SymbolicOperation.CHECK_IDENTITY, "sqrt(x^2) = x", domain: Domain.Real), new()
        {
            ["identity"] = "refuted",
            ["counterexample/x"] = "-3/7",
            ["left"] = "0.428571428571429",
            ["right"] = "-0.428571428571429",
        });

        //
        // Vectors: the exact forms with their LaTeX, the decimals, and the checks:
        //
        Expect(failures, "find the angle between (1, 2, 3) and (4, 5, 6)", Vectors(LinearAlgebraOperation.ANGLE, ["1", "2", "3"], ["4", "5", "6"]), new()
        {
            ["result"] = "arccos(16/77 * sqrt(22))",
            ["decimal"] = "0.225726128552734",
            ["degrees"] = "12.9331544918991",
            ["verification"] = "passed",
        });

        Expect(failures, "take the cross product of (sqrt(2), 0, 1) and (0, sqrt(3), x)", Vectors(LinearAlgebraOperation.CROSS, ["sqrt(2)", "0", "1"], ["0", "sqrt(3)", "x"]), new()
        {
            ["vectors/0"] = "[sqrt(2), 0, 1]",
            ["result"] = "[-sqrt(3), -sqrt(2) * x, sqrt(6)]",
            ["result_latex"] = @"\begin{bmatrix}-\sqrt{3} \\ -\sqrt{2} \cdot x \\ \sqrt{6}\end{bmatrix}",
            ["verification"] = "passed",
        });

        //
        // Matrices: roots and angles as exact values, the common factors and the factored condition of polynomials,
        // and the determinant of AngouriMath, which checks the one of a larger matrix of numbers:
        //
        Expect(failures, "invert ((sqrt(2), 1), (1, sqrt(2)))", Matrix(LinearAlgebraOperation.INVERSE, ["sqrt(2)", "1"], ["1", "sqrt(2)"]), new()
        {
            ["matrix"] = "[[sqrt(2), 1], [1, sqrt(2)]]",
            ["result"] = "[[sqrt(2), -1], [-1, sqrt(2)]]",
            ["decimals/0/0"] = "1.4142135623731",
            ["verification"] = "passed",
        });

        Expect(failures, "invert a rotation by 60 degrees", Matrix(LinearAlgebraOperation.INVERSE, ["cos(pi/3)", "-sin(pi/3)"], ["sin(pi/3)", "cos(pi/3)"]), new()
        {
            ["result"] = "[[1/2, sqrt(3) / 2], [-sqrt(3) / 2, 1/2]]",
        });

        Expect(failures, "take the determinant of a matrix with five rows", Matrix(LinearAlgebraOperation.DETERMINANT, ["2", "1", "0", "0", "0"], ["1", "2", "1", "0", "0"], ["0", "1", "2", "1", "0"], ["0", "0", "1", "2", "1"], ["0", "0", "0", "1", "2"]), new()
        {
            ["result"] = "6",
            ["verification"] = "proved",
        });

        Expect(failures, "solve ((t, 1), (1, t)) x = (1, 1)", LinearAlgebra(new(LinearAlgebraOperation.SOLVE_LINEAR_SYSTEM, [new(["1", "1"])], []) { Matrix = new([["t", "1"], ["1", "t"]]) }), new()
        {
            ["solutions"] = "one",
            ["result"] = "[1 / (t + 1), 1 / (t + 1)]",
            ["condition"] = "not (t + 1) * (t - 1) = 0",
            ["verification"] = "proved",
        });

        //
        // Eigenvalues: written out with a root, and as the roots of a polynomial with their decimals:
        //
        Expect(failures, "find the eigenvectors of ((1, 2), (3, 4))", Matrix(LinearAlgebraOperation.EIGENVECTORS, ["1", "2"], ["3", "4"]), new()
        {
            ["eigenvalues/0/value"] = "(5 - sqrt(33)) / 2",
            ["eigenvalues/1/decimal"] = "5.37228132326901",
            ["diagonalizable"] = "true",
            ["verification"] = "proved",
        });

        Expect(failures, "write the singular values of ((sqrt(2), 0), (0, 1/3))", SingularValuesOfDiagonal("sqrt(2)", "1/3"), new()
        {
            ["approximate"] = "true",
            ["singular_values/decimals/0"] = "1.41421356237310",
            ["singular_values/decimals/1"] = "0.33333333333333",
            ["left_singular_vectors/decimals/1/1"] = "1.00000000000000",
            ["verification"] = "passed",
        });

        Expect(failures, "find the eigenvalues of ((1, 2, 3), (4, 5, 6), (7, 8, 10))", Matrix(LinearAlgebraOperation.EIGENVALUES, ["1", "2", "3"], ["4", "5", "6"], ["7", "8", "10"]), new()
        {
            ["eigenvalues/0/root_of"] = "x ^ 3 - 16 * x ^ 2 - 12 * x + 3",
            ["eigenvalues/0/decimals/2"] = "16.7074933161247",
            ["complete"] = "true",
            ["verification"] = "proved",
        });

        //
        // A polynomial without a formula for its roots, once with coefficients whose digits AngouriMath computes:
        //
        Expect(failures, "solve x^5 + 3*x + 1 = 0", Symbolic(SymbolicOperation.SOLVE, "x^5 + 3*x + 1 = 0"), new()
        {
            ["result"] = "{ x : x ^ 5 + 3 * x + 1 = 0 }",
            ["solutions/0/decimals/2"] = "-0.331989029584509",
            ["solutions/0/decimals/4"] = "1.00506694785886 + 0.937259156692892i",
            ["complete"] = "true",
            ["verification"] = "proved",
        });

        Expect(failures, "solve x^5 + x - sqrt(2) = 0", Symbolic(SymbolicOperation.SOLVE, "x^5 + x - sqrt(2) = 0"), new()
        {
            ["solutions/0/root_of"] = "x ^ 5 + x - sqrt(2)",
            ["complete"] = "true",
        });

        //
        // Systems of equations: polynomials, whose factors AngouriMath finds, and a function, whose inverse it finds:
        //
        Expect(failures, "solve x^2 + y^2 = 25 and x + y = 7", SystemOfEquations("x^2 + y^2 = 25 and x + y = 7", "x", "y"), new()
        {
            ["solutions/0/values/x/value"] = "3",
            ["solutions/1/values/y/value"] = "3",
            ["complete"] = "true",
            ["verification"] = "proved",
        });

        Expect(failures, "solve sin(x) + y = 1 and y = 1/2", SystemOfEquations("sin(x) + y = 1 and y = 1/2", "x", "y"), new()
        {
            ["solutions/0/values/x/value"] = "pi / 6 + 2 * pi * n",
            ["solutions/0/values/y/value"] = "1/2",
            ["solutions/0/holds_for"] = "every integer n",
            ["complete"] = "true",
            ["verification"] = "passed",
        });

        //
        // The formula book: a sum as LaTeX, and written out term by term:
        //
        Expect(failures, "look up the net present value", Formula("net_present_value"), new()
        {
            ["formulas/0/latex"] = @"\mathrm{NPV} = \sum_{t=0}^{n}\frac{\mathrm{CF}_{t}}{{\left(1+r\right)}^{t}}",
            ["formulas/0/written_out_example"] = "CF_0 / (1 + r) ^ 0 + CF_1 / (1 + r) ^ 1 + CF_2 / (1 + r) ^ 2",
        });

        //
        // Cash flows: a discount rate as a formula, and all interest rates, with a formula of the book for the year:
        //
        Expect(failures, "compute a net present value", Financial("""{"operation":"net_present_value","cash_flows":[-121,0,121],"discount_rate":"1/10"}"""), new()
        {
            ["net_present_value"] = "-21",
            ["verification"] = "passed",
        });

        Expect(failures, "find two internal rates of return", Financial("""{"operation":"internal_rate_of_return","cash_flows":[-100,230,-132],"periods_per_year":1}"""), new()
        {
            ["rates/0/exact"] = "1/10",
            ["rates/1/effective_annual_rate_percent"] = "20",
            ["complete"] = "true",
            ["verification"] = "proved",
        });

        //
        // A repayment schedule, whose payment follows from a formula of the book:
        //
        Expect(failures, "compute a repayment schedule", RepaymentSchedule("""{"loan_amount":1000,"annual_rate":"0.12","periods_per_year":12,"repayment":"equal_payments","payment_timing":"end_of_period","rounding":"cents","number_of_payments":3}"""), new()
        {
            ["payment"] = "340.02",
            ["last_payment"] = "340.03",
            ["verification"] = "PASSED",
        });

        //
        // A depreciation schedule, whose rate follows from a formula of the book:
        //
        Expect(failures, "compute a depreciation schedule", DepreciationSchedule("""{"cost":10000,"residual_value":2401,"useful_life":4,"method":"declining_balance","months_in_first_year":12,"rounding":"cents","outputs":[]}"""), new()
        {
            ["rate"] = "0.3",
            ["final_book_value"] = "2401",
            ["verification"] = "PASSED",
        });

        return failures;
    }

    private static Func<JsonObject> Formula(string query) => () => SERVICE.ComputeAsync(_ => LookUpFormulaTool.LookUp(query, new HashSet<string>(StringComparer.Ordinal) { ToolSelectionRules.CALCULATE_TOOL_ID })).GetAwaiter().GetResult();

    private static Func<JsonObject> Financial(string argumentsJson) => () =>
    {
        using var document = JsonDocument.Parse(argumentsJson);
        var request = FinancialArguments.Read(document.RootElement);
        return SERVICE.ComputeAsync(token => FinancialMathematicsTool.Compute(request, token)).GetAwaiter().GetResult();
    };

    private static Func<JsonObject> RepaymentSchedule(string argumentsJson) => () =>
    {
        using var document = JsonDocument.Parse(argumentsJson);
        var request = AmortizationArguments.Read(document.RootElement);
        return SummaryOf(token => new AmortizationComputation(request, token).Compute());
    };

    private static Func<JsonObject> DepreciationSchedule(string argumentsJson) => () =>
    {
        using var document = JsonDocument.Parse(argumentsJson);
        var request = DepreciationArguments.Read(document.RootElement);
        return SummaryOf(token => new DepreciationComputation(request, token).Compute());
    };

    private static JsonObject SummaryOf(Func<CancellationToken, ScheduleAnswer> compute)
    {
        var answer = SERVICE.ComputeAsync(compute).GetAwaiter().GetResult();
        var summary = answer.Summary;
        summary["verification"] = answer.Verification.ToString();
        return summary;
    }

    private static Func<JsonObject> Calculation(string expression, int digits) => () => SERVICE.ComputeAsync(token => CalculateTool.Calculate(expression, digits, token)).GetAwaiter().GetResult();

    private static Func<JsonObject> Symbolic(SymbolicOperation operation, string expression, string? lowerBound = null, string? upperBound = null, string? approach = null, Domain? domain = null) => () => SERVICE.ComputeAsync(token => ComputeSymbolicallyTool.Compute(new SymbolicRequest(operation, expression, null, 1, lowerBound, upperBound, approach, ApproachFrom.BothSides, domain), NullLogger.Instance, token)).GetAwaiter().GetResult();

    private static Func<JsonObject> SystemOfEquations(string equations, params string[] unknowns) => () => SERVICE.ComputeAsync(token => ComputeSymbolicallyTool.Compute(new SymbolicRequest(SymbolicOperation.SOLVE_SYSTEM, equations, null, 1, null, null, null, ApproachFrom.BothSides) { Variables = unknowns }, NullLogger.Instance, token)).GetAwaiter().GetResult();

    private static Func<JsonObject> Vectors(LinearAlgebraOperation operation, params string[][] vectors) => LinearAlgebra(new(operation, [..vectors.Select(entries => new VectorArgument(entries))], []));

    private static Func<JsonObject> Matrix(LinearAlgebraOperation operation, params string[][] rows) => LinearAlgebra(new(operation, [], []) { Matrix = new(rows) });

    /// <summary>
    /// Writes the singular values of a diagonal matrix, which are its entries. The runtime would compute them.
    /// </summary>
    private static Func<JsonObject> SingularValuesOfDiagonal(string first, string second) => () =>
    {
        var request = new LinearAlgebraRequest(LinearAlgebraOperation.SINGULAR_VALUE_DECOMPOSITION, [], []) { Matrix = new([[first, "0"], ["0", second]]) };
        var entries = SERVICE.ComputeAsync(token => NumericalArguments.EntriesOf(request.Matrix, request.Operation).ToMatrix(token)).GetAwaiter().GetResult();
        var identity = new NumericalMatrix(2, 2, [1, 0, 0, 1]);
        return new NumericalAnswerWriter(request).Write(new NumericalSingularValues([entries.Real[0], entries.Real[3]], 1e-15, 2, [], null, identity, identity, [1e-15, 1e-15])).ToJson([]);
    };

    private static Func<JsonObject> LinearAlgebra(LinearAlgebraRequest request) => () => SERVICE.ComputeAsync(token => new LinearAlgebraComputation(request, NullLogger.Instance, token).Compute().ToJson([])).GetAwaiter().GetResult();

    /// <summary>
    /// Runs a computation and compares the values of its result with the expected ones.
    /// </summary>
    /// <param name="failures">Where to add a failure.</param>
    /// <param name="task">What the computation does, completing "The Mathematics tools could not ...".</param>
    /// <param name="compute">The computation.</param>
    /// <param name="expected">The expected values, by their path in the result, e.g., solutions/0/value.</param>
    private static void Expect(List<string> failures, string task, Func<JsonObject> compute, Dictionary<string, string> expected)
    {
        JsonObject result;
        try
        {
            result = compute();
        }
        catch (Exception exception)
        {
            //
            // A member the trimmer removed surfaces as the innermost exception, e.g., below a TypeInitializationException:
            //
            var cause = exception.GetBaseException();
            failures.Add($"The Mathematics tools could not {task}: {cause.GetType().Name}: {cause.Message}");
            return;
        }

        foreach (var (path, value) in expected)
        {
            var actual = TextAt(result, path);
            if (actual != value)
                failures.Add($"The Mathematics tools gave '{actual ?? "nothing"}' instead of '{value}' for {path} when asked to {task}.");
        }
    }

    private static string? TextAt(JsonNode? node, string path)
    {
        foreach (var step in path.Split('/'))
        {
            if (int.TryParse(step, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
                node = node is JsonArray array && index < array.Count ? array[index] : null;
            else
                node = node is JsonObject json ? json[step] : null;
        }

        if (node is null)
            return null;

        return node.GetValueKind() switch
        {
            JsonValueKind.String => node.GetValue<string>(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => node.ToString(),
        };
    }
}