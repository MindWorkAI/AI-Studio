using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using AngouriMath;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks solve_system of compute_symbolically with equations in which the unknowns are multiplied with each other.
/// </summary>
[TestFixture]
public sealed class SolvePolynomialSystemTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static async Task<JsonObject> Solve(string equations, params string[] variables)
    {
        var json = new JsonObject { ["operation"] = "solve_system", ["expression"] = equations, ["variables"] = new JsonArray([..variables.Select(variable => JsonValue.Create(variable))]) };
        using var document = JsonDocument.Parse(json.ToString());
        var arguments = document.RootElement.Clone();
        return await SERVICE.ComputeAsync(token => ComputeSymbolicallyTool.Compute(ComputeSymbolicallyTool.ReadRequest(arguments), NullLogger.Instance, token));
    }

    private static string Text(JsonNode json, string property) => json[property]!.GetValue<string>();

    private static bool IsComplete(JsonObject json) => json["complete"]!.GetValue<bool>();

    private static IEnumerable<string> Issues(JsonObject json) => json["issues"]?.AsArray().Select(issue => issue!.GetValue<string>()) ?? [];

    /// <summary>
    /// The solutions in short, e.g., x = 3, y = 4, and x = root of x ^ 3 - 2, y = 2 * x.
    /// </summary>
    private static string[] Solutions(JsonObject json) =>
    [
        ..json["solutions"]!.AsArray().Select(solution => string.Join(", ", solution!["values"]!.AsObject().Select(value => value.Value!["root_of"] is { } polynomial
            ? $"{value.Key} = root of {polynomial.GetValue<string>()}"
            : $"{value.Key} = {Text(value.Value!, "value")}")))
    ];

    [TestCase("x^2 + y^2 = 25 and x + y = 7", "x = 3, y = 4", "x = 4, y = 3")]
    [TestCase("x^2 + y^2 = 25 and x*y = 12", "x = -4, y = -3", "x = -3, y = -4", "x = 3, y = 4", "x = 4, y = 3")]
    [TestCase("x^2 + y^2 = 4 and y = x + 1", "x = -(1 + sqrt(7)) / 2, y = (1 - sqrt(7)) / 2", "x = (sqrt(7) - 1) / 2, y = (1 + sqrt(7)) / 2")]
    [TestCase("(x - 1)^2 + (y - 2)^2 = 9 and (x + 1)^2 + y^2 = 4", "x = -(5 + sqrt(119)) / 8, y = (3 + sqrt(119)) / 8", "x = (sqrt(119) - 5) / 8, y = (3 - sqrt(119)) / 8")]
    [TestCase("(x - 1)*(y - 2) = 0 and (x - 3)*(y - 4) = 0", "x = 1, y = 4", "x = 3, y = 2")]
    [TestCase("x^2 = 2 and y^2 = 3", "x = -sqrt(2), y = -sqrt(3)", "x = -sqrt(2), y = sqrt(3)", "x = sqrt(2), y = -sqrt(3)", "x = sqrt(2), y = sqrt(3)")]
    [TestCase("x^2 + 1 = 0 and y = x", "x = -i, y = -i", "x = i, y = i")]
    [TestCase("x^2 + y^2 = 1 and x + y = 3", "x = (3 - i * sqrt(7)) / 2, y = (3 + i * sqrt(7)) / 2", "x = (3 + i * sqrt(7)) / 2, y = (3 - i * sqrt(7)) / 2")]
    [TestCase("x^2 + y^2 = 25 and x + y = 7 and x - y = 1", "x = 4, y = 3")]
    [TestCase("x^2 + y^2 = 2 and x + y = sqrt(2)", "x = 0, y = sqrt(2)", "x = sqrt(2), y = 0")]
    [TestCase("y = x^2 and y = 2*x + 3", "x = -1, y = 1", "x = 3, y = 9")]
    public async Task FindsAllSolutions(string equations, params string[] expected)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(expected));
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            Assert.That(Issues(result), Is.Empty);
        }
    }

    [TestCase("x^2 - 2*x*y + y^2 = 0 and x + y = 2", "x = 1, y = 1", Description = "A line touches a curve.")]
    [TestCase("x*y = 0 and x + y = 0", "x = 0, y = 0", Description = "Both factors lead to the same solution.")]
    [TestCase("x^2 + y^2 = 25 and (x - 3)^2 + (y - 4)^2 = 0", "x = 3, y = 4")]
    public async Task ListsASolutionOnlyOnce(string equations, string expected)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { expected }));
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    [Test]
    public async Task SolvesWithThreeUnknowns()
    {
        var spheres = await Solve("x^2 + y^2 + z^2 = 14 and (x - 1)^2 + y^2 + z^2 = 13 and x^2 + (y - 1)^2 + z^2 = 11", "x", "y", "z");
        var symmetric = await Solve("x + y + z = 6 and x*y + y*z + z*x = 11 and x*y*z = 6", "x", "y", "z");
        var products = await Solve("x*y = 6 and y*z = 12 and x*z = 8", "x", "y", "z");
        var multiplier = await Solve("2*x + k*y = 0 and 2*y + k*x = 0 and x*y = 1", "x", "y", "k");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(spheres), Is.EqualTo(new[] { "x = 1, y = 2, z = -3", "x = 1, y = 2, z = 3" }));
            Assert.That(Solutions(symmetric), Is.EqualTo(new[] { "x = 1, y = 2, z = 3", "x = 1, y = 3, z = 2", "x = 2, y = 1, z = 3", "x = 2, y = 3, z = 1", "x = 3, y = 1, z = 2", "x = 3, y = 2, z = 1" }));
            Assert.That(Solutions(products), Is.EqualTo(new[] { "x = -2, y = -3, z = -4", "x = 2, y = 3, z = 4" }));
            Assert.That(Solutions(multiplier), Is.EqualTo(new[] { "x = -1, y = -1, k = -2", "x = -i, y = i, k = 2", "x = i, y = -i, k = 2", "x = 1, y = 1, k = -2" }));
            foreach (var result in new[] { spheres, symmetric, products, multiplier })
            {
                Assert.That(IsComplete(result), Is.True);
                Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            }
        }
    }

    [Test]
    public async Task DescribesSolutionsByTheRootsOfAPolynomial()
    {
        var result = await Solve("x^2 + y = 3 and y^2 + x = 5", "x", "y");
        var described = result["solutions"]![1]!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { "x = 1, y = 2", "x = root of x ^ 3 + x ^ 2 - 5 * x - 4, y = 3 - x ^ 2" }));
            Assert.That(described.AsObject().Select(property => property.Key), Is.EqualTo(new[] { "values", "decimals" }));
            Assert.That(described["values"]!["x"]!.AsObject().Select(property => property.Key), Is.EqualTo(new[] { "root_of", "root_of_latex" }));
            Assert.That(described["decimals"]!.AsArray().Select(root => $"{Text(root!, "x")} | {Text(root!, "y")}"), Is.EqualTo(new[] { "-2.3913823806309 | -2.71870969039191", "-0.77286555782931 | 2.40267882952119", "2.16424793846021 | -1.68396913912927" }));
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    [Test]
    public async Task SaysThatThereAreNoValuesWithoutAFormula()
    {
        var result = await Solve("x^3 + y = 2 and y^3 + x = 3", "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { "x = root of x ^ 9 - 6 * x ^ 6 + 12 * x ^ 3 - x - 5, y = 2 - x ^ 3" }));
            Assert.That(result["solutions"]![0]!.AsObject().ContainsKey("decimals"), Is.False);
            Assert.That(IsComplete(result), Is.False);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            Assert.That(Issues(result), Is.EqualTo(new[] { "Solution 1: the tool knows no formula for the roots of the polynomial, so there are neither values nor decimals for them." }));
        }
    }

    /// <summary>
    /// The coefficients of the polynomial are integers with up to 75 digits times different roots, of which only 21 digits are left. With too few digits, the check would refuse the right solution.
    /// </summary>
    [Test]
    public async Task GivesCertainDecimalsWhenLongTermsCancel()
    {
        const string FIRST = "sqrt(2)*x^2 + sqrt(3)*x*y + sqrt(5)*y^2 + sqrt(7)*x + sqrt(11)*y - 1";
        const string SECOND = "sqrt(11)*x^2 + sqrt(7)*x*y + sqrt(5)*y^2 + sqrt(3)*x + sqrt(2)*y - 2";
        var result = await Solve($"{FIRST} = 0 and {SECOND} = 0", "x", "y");
        var decimals = result["solutions"]![0]!["decimals"]!.AsArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(decimals, Has.Count.EqualTo(4));
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
            foreach (var equation in new[] { FIRST, SECOND })
                foreach (var numbers in decimals)
                    Assert.That((double)MathExpressionReader.Read(equation, "equation").Substitute("x", MathExpressionReader.Read(Text(numbers!, "x"), "x")).Substitute("y", MathExpressionReader.Read(Text(numbers!, "y"), "y")).Abs().EvalNumerical(), Is.LessThan(1e-12));
        }
    }

    [Test]
    public async Task ComputesSharedRootsOnce()
    {
        var result = await Solve("x^3 = x + 1 and y^2 = 2", "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { "x = root of x ^ 3 - x - 1, y = -sqrt(2)", "x = root of x ^ 3 - x - 1, y = sqrt(2)" }));
            Assert.That(result["solutions"]!.AsArray().Select(solution => Text(solution!["decimals"]![2]!, "x")), Is.All.EqualTo("1.32471795724475"));
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    [TestCase("x*y = 1 and x = 0")]
    [TestCase("x*y = 1 and x*y = 2")]
    [TestCase("x^2 + y^2 = 1 and x + y = 1 and x*y = 5")]
    [TestCase("(x^2 - 1)/(x - 1) = 2 and y = x", Description = "The only candidate makes a divisor 0.")]
    public async Task ProvesThatThereIsNoSolution(string equations)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.Empty);
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            Assert.That(Issues(result), Is.EqualTo(new[] { "The system has no solution." }));
        }
    }

    [TestCase("1/x + 1/y = 1/2 and x + y = 9", "x = 3, y = 6", "x = 6, y = 3")]
    [TestCase("x/(x - 1) = y and x*y = y", "x = 0, y = 0")]
    [TestCase("x^(-1) = y and y^(-2) = 4", "x = -2, y = -1/2", "x = 2, y = 1/2")]
    [TestCase("(x^4 - x)/x = 1 and y = x", "x = root of x ^ 3 - 2, y = x")]
    public async Task LeavesOutWhatMakesADivisorZero(string equations, params string[] expected)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(expected));
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    [Test]
    public async Task StatesTheConditionOnGivenVariables()
    {
        var circle = await Solve("x^2 + y^2 = r^2 and y = m*x", "x", "y");
        var sum = await Solve("x + y = s and x*y = p", "x", "y");
        var contradiction = await Solve("x*y = a and x*y = b", "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(circle), Is.EqualTo(new[] { "x = -r * (1 + m ^ 2) ^ (-1/2), y = -r * m * sqrt(m ^ 2 + 1) / (m ^ 2 + 1)", "x = r * (1 + m ^ 2) ^ (-1/2), y = r * m * sqrt(m ^ 2 + 1) / (m ^ 2 + 1)" }));
            Assert.That(Text(circle, "condition"), Is.EqualTo("not m ^ 2 + 1 = 0"));
            Assert.That(Issues(circle), Has.Member("For values which violate the condition, the system can have no solution, or further ones."));
            Assert.That(Solutions(sum), Is.EqualTo(new[] { "x = (s - sqrt(s ^ 2 - 4 * p)) / 2, y = (s + sqrt(s ^ 2 - 4 * p)) / 2", "x = (s + sqrt(s ^ 2 - 4 * p)) / 2, y = (s - sqrt(s ^ 2 - 4 * p)) / 2" }));
            Assert.That(sum.ContainsKey("condition"), Is.False);
            Assert.That(Text(sum, "verification"), Is.EqualTo("proved"));
            Assert.That(Solutions(contradiction), Is.Empty);
            Assert.That(Text(contradiction, "condition"), Is.EqualTo("not a - b = 0"));
            Assert.That(Issues(contradiction), Has.Member("For values which violate the condition, the system can have solutions."));
        }
    }

    [Test]
    public async Task SaysThatThereAreNoValuesWithGivenVariables()
    {
        var result = await Solve("x^3 + x = a and y = x^2", "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { "x = root of x ^ 3 + x - a, y = x ^ 2" }));
            Assert.That(IsComplete(result), Is.False);
            Assert.That(Issues(result), Has.Member("Solution 1: the polynomial has variables, so there are neither values nor decimals for its roots."));
        }
    }

    /// <summary>
    /// The largest systems which the limits let through, or refuse only after a while.
    /// </summary>
    [TestCase("x^2 = 2 and y^2 = 3 and z^2 = 5 and u^2 = 7 and v^2 = 11", "x y z u v", null)]
    [TestCase("a^2 + b*c = 1 and b^2 + c*d = 2 and c^2 + d*f = 3 and d^2 + f*a = 4 and f^2 + a*b = 5", "a b c d f", null, Description = "MAX_SYSTEM_MATRIX_SIZE")]
    [TestCase("x^12*y + y^12 + x = 1 and y^12*x + x^12 + y*x = 2", "x y", null, Description = "MAX_SYSTEM_MATRIX_SIZE")]
    [TestCase("a^2 = 1 and b^2 = 1 and c^2 = 1 and d^2 = 1 and f^2 = 1 and g^2 = 1 and h^2 = 1", "a b c d f g h", "The system falls into more than 500 cases, which is the limit of the tool.")]
    [TestCase("a^2 = 1 and b^2 = 1 and c^2 = 1 and d^2 = 1 and f^2 = 1 and g^2 = 1", "a b c d f g", "The solutions have about 23,616 characters together, but at most 20,000 are returned.")]
    [TestCase("sqrt(2)*x^2 + sqrt(3)*x*y + sqrt(5)*y^2 + sqrt(7)*x + sqrt(11)*y = 1 and sqrt(13)*x^2 + sqrt(17)*x*y + sqrt(19)*y^2 + sqrt(23)*x + sqrt(29)*y = 2", "x y", "The exact result needs more than 1,000,000 steps, which is the limit of the tool.")]
    [TestCase("x^2 + a_1*x*y + a_2*y^2 + a_3*x = a_4 and x^2 + b_1*x*y + b_2*y^2 + b_3*y = b_4", "x y", "The exact result needs more than 1,000,000 steps, which is the limit of the tool.")]
    [TestCase("(10^700 + 1)*x^2 + (10^700 + 3)*x*y + (10^700 + 7)*y^2 = 1 and (10^700 + 9)*x^2 + (10^700 + 11)*x*y + (10^700 + 13)*y^2 = 2", "x y", "The exact result may contain numbers with about")]
    public async Task StaysWithinItsLimits(string equations, string variables, string? refusal)
    {
        var started = Stopwatch.GetTimestamp();
        var answer = Solve(equations, variables.Split(' '));
        if (refusal is null)
            Assert.That(Text(await answer, "verification"), Is.EqualTo("proved").Or.EqualTo("not_possible"));
        else
            Assert.That(async () => await answer, Throws.TypeOf<MathComputationException>().With.Message.StartsWith(refusal));

        // On a Mac, all of them take less than 2 seconds. The time budget of the tool would only end them after 20:
        Assert.That(Stopwatch.GetElapsedTime(started), Is.LessThan(TimeSpan.FromSeconds(15)));
    }

    /// <summary>
    /// Random systems which are made to have a certain solution. It has to be among those the tool finds, or the tool has to say that something is missing.
    /// </summary>
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public async Task NeverLosesASolution(int seed)
    {
        var random = new Random(seed);
        for (var round = 0; round < 8; round++)
        {
            Entity x = random.Next(-4, 5);
            Entity y = random.Next(-4, 5);
            string[] equations = [..Enumerable.Range(0, 2).Select(_ => EquationWith(random, x, y))];
            var result = await Solve(string.Join(" and ", equations), "x", "y");
            Assert.That(!IsComplete(result) && !result.ContainsKey("solutions") || result["solutions"]!.AsArray().Any(solution => Holds(solution!["values"]!, x, y)), Is.True, () => $"{string.Join(" and ", equations)} has the solution ({x}, {y}): {result}");
            Assert.That(Text(result, "verification"), Is.EqualTo("proved").Or.EqualTo("not_possible"), () => string.Join(" and ", equations));
        }
    }

    private static string EquationWith(Random random, Entity x, Entity y)
    {
        string[] terms = ["x^2", "x*y", "y^2", "x", "y"];
        var left = string.Join(" + ", terms.Where(_ => random.Next(3) > 0).DefaultIfEmpty("x").Select(term => $"({random.Next(1, 6) * (random.Next(2) * 2 - 1)})*{term}"));
        return $"{left} = {MathExpressionReader.Read(left, "expression").Substitute(MathS.Var("x"), x).Substitute(MathS.Var("y"), y).EvalNumerical()}";
    }

    private static bool Holds(JsonNode values, Entity x, Entity y)
    {
        // Each value, or the polynomial of its roots, is an expression in the unknown which stays:
        return new[] { "x", "y" }.Zip([x, y], (name, value) =>
        {
            var polynomial = values[name]!["root_of"];
            var expression = MathExpressionReader.Read(polynomial?.GetValue<string>() ?? Text(values[name]!, "value"), "value").Substitute(MathS.Var("x"), x).Substitute(MathS.Var("y"), y);
            return expression.EvalNumerical() == (polynomial is null ? value.EvalNumerical() : 0);
        }).All(holds => holds);
    }
}