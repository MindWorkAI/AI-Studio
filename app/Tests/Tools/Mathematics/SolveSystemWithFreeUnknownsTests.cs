using System.Diagnostics;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;

using AngouriMath;

using static AIStudio.Tests.Tools.Mathematics.SystemAnswers;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks solve_system of compute_symbolically with fewer polynomial equations than unknowns.
/// </summary>
[TestFixture]
public sealed class SolveSystemWithFreeUnknownsTests
{
    private static string[] FreeParameters(JsonObject json) => [..json["free_parameters"]!.AsArray().Select(parameter => parameter!.GetValue<string>())];

    [TestCase("x^2 + y^2 = 1", "x y", "p_1", "x = -sqrt(1 - p_1 ^ 2), y = p_1", "x = sqrt(1 - p_1 ^ 2), y = p_1")]
    [TestCase("x^2 = y^2", "x y", "p_1", "x = p_1, y = -p_1", "x = p_1, y = p_1")]
    [TestCase("x^2 + y^2 = r^2", "x y", "p_1", "x = -sqrt(r ^ 2 - p_1 ^ 2), y = p_1", "x = sqrt(r ^ 2 - p_1 ^ 2), y = p_1")]
    [TestCase("x^2 = 4 and x*y*z = 0", "x y z", "p_1", "x = -2, y = 0, z = p_1", "x = 2, y = 0, z = p_1", "x = -2, y = p_1, z = 0", "x = 2, y = p_1, z = 0")]
    [TestCase("x*y = 0 and x*z = 0", "x y z", "p_1 p_2", "x = 0, y = p_1, z = p_2", "x = p_1, y = 0, z = 0", Description = "The solutions have different numbers of parameters.")]
    [TestCase("x^2 + y^2 = 1 and (x^2 + y^2)*z = z", "x y z", "p_1 p_2", "x = -sqrt(1 - p_1 ^ 2), y = p_1, z = p_2", "x = sqrt(1 - p_1 ^ 2), y = p_1, z = p_2", Description = "The second equation follows from the first.")]
    public async Task LetsAnUnknownHaveAnyValue(string equations, string variables, string parameters, params string[] expected)
    {
        var result = await Solve(equations, variables.Split(' '));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(expected));
            Assert.That(FreeParameters(result), Is.EqualTo(parameters.Split(' ')));
            Assert.That(result.ContainsKey("condition"), Is.False);
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    /// <summary>
    /// A solution holds only where nothing divides by 0. What remains for the other values of the parameter is a solution of its own, or there is none.
    /// </summary>
    [TestCase("x*y = 1", "x y", "x = 1 / p_1, y = p_1, not p_1 = 0")]
    [TestCase("x*y = x", "x y", "x = 0, y = p_1", "x = p_1, y = 1")]
    [TestCase("(x^2 + y^2 - 1)/(y - 1) = 0", "x y", "x = -sqrt(1 - p_1 ^ 2), y = p_1, not p_1 - 1 = 0", "x = sqrt(1 - p_1 ^ 2), y = p_1, not p_1 - 1 = 0")]
    [TestCase("x*y + z = 1 and x + y*z = 1", "x y z", "x = p_1, y = 1, z = 1 - p_1", "x = 1 / (p_1 + 1), y = p_1, z = 1 / (p_1 + 1), not p_1 + 1 = 0")]
    [TestCase("x*y*z = 1 and x + y = 2", "x y z", "x = p_1, y = 2 - p_1, z = -1 / (p_1 ^ 2 - 2 * p_1), not p_1 * (p_1 - 2) = 0")]
    [TestCase("a*x + b*y = 1 and c*x + d*y = 2", "a b c d x y", "a = p_1, b = (1 - p_1 * p_3) / p_4, c = p_2, d = (2 - p_2 * p_3) / p_4, x = p_3, y = p_4, not p_4 = 0", "a = 1 / p_3, b = p_1, c = 2 / p_3, d = p_2, x = p_3, y = 0, not p_3 = 0")]
    public async Task LooksForSolutionsWhereADivisorIsZero(string equations, string variables, params string[] expected)
    {
        var result = await Solve(equations, variables.Split(' '));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(expected));
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    [Test]
    public async Task FindsSingleSolutionsNextToAFamily()
    {
        var result = await Solve("x^2 + y^2 + z^2 = 9 and x*y + z = 1", "x", "y", "z");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result).Skip(2), Is.EqualTo(new[] { "x = -9 * i / 2, y = -i, z = 11/2", "x = 9 * i / 2, y = i, z = 11/2" }));
            Assert.That(result["solutions"]!.AsArray().Take(2).Select(solution => Text(solution!, "condition")), Is.All.EqualTo("not p_1 ^ 2 + 1 = 0"));
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    [Test]
    public async Task KeepsTheNamesOfTheSystemAndItsConditionApart()
    {
        var result = await Solve("p_1*x*y = 1", "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { "x = 1 / (p_1 * q_1), y = q_1, not q_1 = 0" }));
            Assert.That(FreeParameters(result), Is.EqualTo(new[] { "q_1" }));
            Assert.That(Text(result, "condition"), Is.EqualTo("not p_1 = 0"));
        }
    }

    [Test]
    public async Task DescribesFamiliesByTheRootsOfAPolynomial()
    {
        var result = await Solve("x^3 + x + y^3 = 5", "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { "x = root of x ^ 3 + x + p_1 ^ 3 - 5, y = p_1" }));
            Assert.That(IsComplete(result), Is.False);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            Assert.That(Issues(result), Is.EqualTo(new[] { "Solution 1: the polynomial has variables, so there are neither values nor decimals for its roots." }));
        }
    }

    [Test]
    public async Task ProvesThatThereIsNoSolution()
    {
        var result = await Solve("x^2 + y^2 + z^2 = 1 and x^2 + y^2 + z^2 = 2", "x", "y", "z");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.Empty);
            Assert.That(result.ContainsKey("free_parameters"), Is.False);
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    [TestCase("x^2 + x*y + y^2 + z^2 = 7 and x^2 - y^2 + x*z + z = 2", "x y z", null)]
    [TestCase("x_1^2 + x_2^2 + x_3^2 + x_4^2 + x_5^2 + x_6^2 + x_7^2 + x_8^2 = 1", "x_1 x_2 x_3 x_4 x_5 x_6 x_7 x_8", null)]
    [TestCase("x^3 + 3*x*y + 2*y^3 + z^2 = 5 and 2*x^2 - x*y + 7*y^2 - z^2 = 11", "x y z", "The exact result needs more than 1,000,000 steps, which is the limit of the tool.")]
    [TestCase("x_1*x_2 + x_3*x_4 + x_5*x_6 = 1 and x_1*x_4 + x_2*x_3 + x_5^2 = 2 and x_1 + x_2^2 = x_6", "x_1 x_2 x_3 x_4 x_5 x_6", "The exact result needs more than 1,000,000 steps, which is the limit of the tool.")]
    public async Task StaysWithinItsLimits(string equations, string variables, string? refusal)
    {
        var started = Stopwatch.GetTimestamp();
        var answer = Solve(equations, variables.Split(' '));
        if (refusal is null)
            Assert.That(Text(await answer, "verification"), Is.EqualTo("proved").Or.EqualTo("passed"));
        else
            Assert.That(async () => await answer, Throws.TypeOf<MathComputationException>().With.Message.StartsWith(refusal));

        // On a Mac, all of them take less than 3 seconds. The time budget of the tool would only end them after 20:
        Assert.That(Stopwatch.GetElapsedTime(started), Is.LessThan(TimeSpan.FromSeconds(15)));
    }

    /// <summary>
    /// Random systems which are made to have a certain solution. Unless the tool says that something is missing, it has to be a member of a family or a solution of its own.
    /// </summary>
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public async Task NeverLosesASolution(int seed)
    {
        string[] names = ["x", "y", "z"];
        var random = new Random(seed);
        for (var round = 0; round < 15; round++)
        {
            string[] unknowns = [..names.Take(random.Next(2, 4))];
            var solution = unknowns.ToDictionary(name => name, _ => (Entity)random.Next(-2, 3));
            string[] equations = [..Enumerable.Range(0, unknowns.Length - 1).Select(_ => EquationWith(random, solution))];
            var system = string.Join(" and ", equations);
            unknowns = [..unknowns.Where(system.Contains)];
            var result = await Solve(system, unknowns);
            Assert.That(!IsComplete(result) && !result.ContainsKey("solutions") || HasSolution(result, unknowns.ToDictionary(name => name, name => solution[name])), Is.True, () => $"{system} has the solution {string.Join(", ", solution)}: {result}");
            Assert.That(Text(result, "verification"), Is.EqualTo("proved").Or.EqualTo("passed"), system);
        }
    }

    /// <summary>
    /// An equation with up to three products of two unknowns or fewer, which some numbers solve.
    /// </summary>
    private static string EquationWith(Random random, IReadOnlyDictionary<string, Entity> solution)
    {
        string[] names = [..solution.Keys];
        var left = string.Join(" + ", Enumerable.Range(0, random.Next(1, 4)).Select(_ => $"({random.Next(1, 4) * (random.Next(2) * 2 - 1)})*{string.Join('*', Enumerable.Range(0, random.Next(1, 3)).Select(_ => names[random.Next(names.Length)]))}"));
        return $"{left} = {solution.Aggregate(MathExpressionReader.Read(left, "expression"), (value, pair) => value.Substitute(MathS.Var(pair.Key), pair.Value)).EvalNumerical()}";
    }
}