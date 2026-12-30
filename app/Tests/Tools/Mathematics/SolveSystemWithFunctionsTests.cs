using System.Diagnostics;

using AIStudio.Tools.Mathematics;

using AngouriMath;

using static AIStudio.Tests.Tools.Mathematics.SystemAnswers;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks solve_system of compute_symbolically with functions such as sin, e^x, ln, and roots.
/// </summary>
[TestFixture]
public sealed class SolveSystemWithFunctionsTests
{
    private const string EVERY_N = "every integer n";

    private const string EVERY_N_AND_M = "every integer n and every integer m";

    [TestCase("ln(x) + ln(y) = 0 and x + y = 5/2", "x y", "x = 1/2, y = 2", "x = 2, y = 1/2")]
    [TestCase("sqrt(x) = y and x + y = 2", "x y", "x = 1, y = 1", Description = "x = 4 and y = -2 solve only the square of the first equation.")]
    [TestCase("sqrt(x + sqrt(y)) = 3 and x - y = 3", "x y", "x = 7, y = 4")]
    [TestCase("sqrt(x) + sqrt(y) + sqrt(z) = 6 and x + y + z = 14 and sqrt(x)*sqrt(y)*sqrt(z) = 6", "x y z", "x = 1, y = 4, z = 9", "x = 1, y = 9, z = 4", "x = 4, y = 1, z = 9", "x = 4, y = 9, z = 1", "x = 9, y = 1, z = 4", "x = 9, y = 4, z = 1")]
    [TestCase("1/sqrt(x) + 1/sqrt(y) = 5/6 and x + y = 13", "x y", "x = 4, y = 9", "x = 9, y = 4")]
    [TestCase("tan(x) = y and y^2 = 3", "x y", "x = pi * n - pi / 3, y = -sqrt(3), " + EVERY_N, "x = pi / 3 + pi * n, y = sqrt(3), " + EVERY_N)]
    [TestCase("r*cos(t) = 3 and r*sin(t) = 4", "r t", "r = 5, t = arctan(4/3) + 2 * pi * n, " + EVERY_N, "r = -5, t = arctan(4/3) + pi + 2 * pi * n, " + EVERY_N)]
    [TestCase("3*sin(x) + 4*cos(x) = 5 and y = x", "x y", "x = arccos(4/5) + 2 * pi * n, y = arccos(4/5) + 2 * pi * n, " + EVERY_N)]
    [TestCase("2^x + 3^y = 17 and 2^(x+2) - 3^(y+1) = 5", "x y", "x = 3 + 2 * i * pi * n / ln(2), y = 2 + 2 * i * pi * m / ln(3), " + EVERY_N_AND_M, Description = "For n = 0 and m = 0, these are 3 and 2.")]
    [TestCase("sin(x+y) = 1 and cos(x-y) = 1", "x y", "x = pi / 4 + pi * m, y = pi / 4 + 2 * pi * n - pi * m, " + EVERY_N_AND_M)]
    [TestCase("sin(x) = 1/2 and cos(x) = sqrt(3)/2", "x", "x = pi / 6 + 2 * pi * n, " + EVERY_N, Description = "The other angle with this sine has another cosine.")]
    [TestCase("(x + y)^2 = 4 and e^(x - y) = 1 and x - y = 0", "x y", "x = -1, y = -1", "x = 1, y = 1")]
    public async Task FindsAllSolutions(string equations, string variables, params string[] expected)
    {
        var result = await Solve(equations, variables.Split(' '));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(expected));
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
        }
    }

    /// <summary>
    /// Where the unknown stands below a fraction, a family may hold a member without a value, and a tangent has none where the cosine is 0.
    /// </summary>
    [TestCase("tan(x)*cos(x) = 0", "x = pi * n, " + EVERY_N, Description = "cos(x) = 0 leaves tan(x) without a value.")]
    [TestCase("tan(x)*sin(2*x) = 0", "x = pi * n, " + EVERY_N)]
    [TestCase("tan(1/x) = 0", "x = 1 / (pi * n), not n = 0, " + EVERY_N)]
    [TestCase("sin(x)/x = 0", "x = 2 * pi * n, not n = 0, " + EVERY_N, "x = pi + 2 * pi * n, " + EVERY_N)]
    [TestCase("cos(1/(x+1)) = 1/2", "x = (3 - 6 * pi * n - pi) / (6 * pi * n + pi), " + EVERY_N, "x = (pi - 6 * pi * n + 3) / (6 * pi * n - pi), " + EVERY_N, Description = "6 * pi * n - pi is 0 for no integer.")]
    [TestCase("sin(1/(x+1)) = 0", "x = (1 - 2 * pi * n) / (2 * pi * n), not n = 0, " + EVERY_N, "x = (1 - 2 * pi * n - pi) / (2 * pi * n + pi), " + EVERY_N)]
    [TestCase("arcsin(x) = 1/2", "x = sin(1/2)")]
    [TestCase("arcsin(x) = a", "x = sin(a), arcsin(sin(a)) = a")]
    [TestCase("x*e^x = 2", "x = lambertw(n, 2), " + EVERY_N)]
    public async Task FindsAllSolutionsForASingleUnknown(string equation, params string[] expected)
    {
        var result = await Solve(equation, "x");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(expected));
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
        }
    }

    /// <summary>
    /// A power of zero is 1 wherever its base is not 0, and 0^0 has no value.
    /// </summary>
    [TestCase("x^0 = 1", "x", "x = p_1, not p_1 = 0")]
    [TestCase("sin(x)^0 = 1", "x", "x = p_1, not sin(p_1) = 0")]
    [TestCase("x^0 = 2", "x")]
    [TestCase("x^0 + x = 3", "x", "x = 2")]
    [TestCase("x^0 + x = 1", "x", Description = "Only 0 would solve x = 0, and has no value here.")]
    [TestCase("x^2 = x*x^0", "x", "x = 1")]
    [TestCase("(x - 1)^0 * (x^2 - 1) = 0", "x", "x = -1")]
    [TestCase("x^0 + y = 3 and x*y = 4", "x y", "x = 2, y = 2")]
    [TestCase("(x - y)^0 = 1 and x + y = 2", "x y", "x = p_1, y = 2 - p_1, not p_1 - 1 = 0")]
    [TestCase("sin(x)^0 + y = 2 and y = x", "x y", "x = 1, y = 1")]
    public async Task TakesAPowerOfZeroForOne(string equations, string variables, params string[] expected)
    {
        var result = await Solve(equations, variables.Split(' '));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(expected));
            Assert.That(IsComplete(result), Is.True);
        }
    }

    [TestCase("sin(x)^2 + cos(x)^2 = 1", "x", "x = p_1", "proved")]
    [TestCase("tan(x) = tan(x)", "x", "x = p_1, not cos(p_1) = 0", "proved")]
    [TestCase("tan(x)*cos(x) = sin(x)", "x", "x = p_1, not cos(p_1) = 0", "passed")]
    [TestCase("e^ln(x) = x", "x", "x = p_1, not p_1 = 0", "passed")]
    [TestCase("sin(x + y) = sin(x)*cos(y) + cos(x)*sin(y)", "x y", "x = p_1, y = p_2", "passed")]
    public async Task SaysForWhichValuesAnIdentityHolds(string equation, string variables, string expected, string verification)
    {
        var result = await Solve(equation, variables.Split(' '));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { expected }));
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo(verification));
        }
    }

    /// <summary>
    /// AngouriMath loses the first family of sin(1/x) = 0, and gives numbers which solve nothing for sin(x/2) = cos(x).
    /// </summary>
    [TestCase("sin(1/x) = 0 and y = x", "x = 1 / (2 * pi * n), y = 1 / (2 * pi * n), not n = 0, " + EVERY_N, "x = 1 / (2 * pi * n + pi), y = 1 / (2 * pi * n + pi), " + EVERY_N)]
    [TestCase("sin(x/2) = cos(x) and y = 2*x", "x = 4 * pi * n - pi, y = 8 * pi * n - 2 * pi, " + EVERY_N, "x = 5 * pi / 3 + 4 * pi * n, y = 10 * pi / 3 + 8 * pi * n, " + EVERY_N, "x = pi / 3 + 4 * pi * n, y = 2 * pi / 3 + 8 * pi * n, " + EVERY_N)]
    [TestCase("sin(x + pi/3) = cos(x) and y = 2*x", "x = pi / 12 + 2 * pi * n, y = pi / 6 + 4 * pi * n, " + EVERY_N, "x = 2 * pi * n - 11 * pi / 12, y = 4 * pi * n - 11 * pi / 6, " + EVERY_N)]
    public async Task SolvesWhatTheLibraryDoesNotSolveReliably(string equations, params string[] expected)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(expected));
            Assert.That(IsComplete(result), Is.True);
        }
    }

    /// <summary>
    /// For some members of a family, the other equation may hold for every value, or for none.
    /// </summary>
    [TestCase("sin(x) = 0 and x*cos(y) = x", "x = 0, y = p_1", "x = 2 * pi * m, y = 2 * pi * n, " + EVERY_N_AND_M, "x = pi + 2 * pi * m, y = 2 * pi * n, " + EVERY_N_AND_M)]
    [TestCase("sin(x) = 0 and cos(x)*e^y + e^y = 1 + cos(x)", "x = 2 * pi * m, y = 2 * i * pi * n, " + EVERY_N_AND_M, "x = pi + 2 * pi * m, y = 2 * i * pi * n, " + EVERY_N_AND_M, "x = pi + 2 * pi * n, y = p_1, " + EVERY_N)]
    [TestCase("sin(x) = 1/2 and cos(x - y + pi/3) + cos(3*x + y) = 0", "x = pi / 6 + 2 * pi * n, y = p_1, " + EVERY_N, "x = 5 * pi / 6 + 2 * pi * n, y = 2 * pi * m - pi / 6, " + EVERY_N_AND_M, "x = 5 * pi / 6 + 2 * pi * n, y = 5 * pi / 6 + 2 * pi * m, " + EVERY_N_AND_M)]
    [TestCase("sin(x) = 0 and x*cos(y) = 1", "x = 2 * pi * n, y = arccos(1 / (2 * pi * n)) + 2 * pi * m, not n = 0, " + EVERY_N_AND_M, "x = 2 * pi * n, y = 2 * pi * m - arccos(1 / (2 * pi * n)), not n = 0, " + EVERY_N_AND_M, "x = pi + 2 * pi * n, y = arccos(1 / (pi + 2 * pi * n)) + 2 * pi * m, " + EVERY_N_AND_M, "x = pi + 2 * pi * n, y = 2 * pi * m - arccos(1 / (pi + 2 * pi * n)), " + EVERY_N_AND_M)]
    public async Task LooksAtTheMembersOfAFamily(string equations, params string[] expected)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(expected));
            Assert.That(IsComplete(result), Is.True);
        }
    }

    /// <summary>
    /// AngouriMath divides by cos(a) here without saying so.
    /// </summary>
    [TestCase("cos(a+x) + cos(a-x) = b and y = x", "not cos(a) = 0", "x = arccos(b / (2 * cos(a))) + 2 * pi * n, y = arccos(b / (2 * cos(a))) + 2 * pi * n, " + EVERY_N, "x = 2 * pi * n - arccos(b / (2 * cos(a))), y = 2 * pi * n - arccos(b / (2 * cos(a))), " + EVERY_N)]
    [TestCase("cos(a*x) = 1/2 and y = a*x", "not a = 0", "x = pi / (3 * a) + 2 * pi * n / a, y = pi / 3 + 2 * pi * n, " + EVERY_N, "x = 2 * pi * n / a - pi / (3 * a), y = 2 * pi * n - pi / 3, " + EVERY_N)]
    [TestCase("e^(a*x) = 2 and y = a*x", "not a = 0", "x = ln(2) / a + 2 * i * pi * n / a, y = ln(2) + 2 * i * pi * n, " + EVERY_N)]
    public async Task NamesTheConditionForTheGivenVariables(string equations, string condition, params string[] expected)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(expected));
            Assert.That(Text(result, "condition"), Is.EqualTo(condition));
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Issues(result), Has.Member("For values which violate the condition, there can be no solution, or further ones."));
        }
    }

    [TestCase("sqrt(x) = a and x + y = 1", "x = a ^ 2, y = 1 - a ^ 2, sqrt(a ^ 2) = a")]
    [TestCase("sqrt(x) = y", "x = p_1 ^ 2, y = p_1, sqrt(p_1 ^ 2) = p_1")]
    public async Task SaysForWhichValuesARootHasTheRightSign(string equations, string expected)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { expected }));
            Assert.That(IsComplete(result), Is.True);
        }
    }

    [TestCase("sqrt(x) = -2 and x + y = 1")]
    [TestCase("sqrt(x) + sqrt(y) = -1 and x + y = 5")]
    [TestCase("e^x = y and e^x = y + 1")]
    [TestCase("e^x = 0 and y = x")]
    [TestCase("abs(x) = -1 and y = x")]
    public async Task ProvesThatThereIsNoSolution(string equations)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.Empty);
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    /// <summary>
    /// The tool must not claim that there is no solution when it only found none.
    /// </summary>
    [TestCase("e^x = y and x + y = 1", Description = "(0, 1) is one.")]
    [TestCase("x^(1/3) = -2 and y = x", Description = "Over the real numbers, it is -8, since the tool takes (-8)^(1/3) for -2 as well.")]
    [TestCase("abs(x) = 2 and y = x", Description = "They are -2, 2, and 2 * e^(i * t) for every real t.")]
    [TestCase("ln(x) - ln(x) + x = 0 and y = x", Description = "ln(0) has no value.")]
    [TestCase("sin(3*x) + cos(5*x) = 1 and y = x")]
    [TestCase("tan(x)*cotan(x) = 0 and y = x", Description = "Where one of them is 0, the other one has no value.")]
    public async Task SaysWhenItCannotDecide(string equations)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ContainsKey("solutions"), Is.False);
            Assert.That(IsComplete(result), Is.False);
            Assert.That(Issues(result), Has.Member("The tool found neither a solution of this system nor a proof that it has none."));
        }
    }

    [TestCase("(x-1)*(sin(x)+y-1) = 0 and x + y = 1", "x = 1, y = 0")]
    [TestCase("sin(x) = 0 and cos(x*y) = 1", "x = 2 * pi * m, y = n / m, not m = 0, " + EVERY_N_AND_M, "x = pi + 2 * pi * m, y = 2 * n / (2 * m + 1), " + EVERY_N_AND_M, Description = "For x = 0, y may have any value.")]
    public async Task SaysThatThereMayBeFurtherSolutions(string equations, params string[] expected)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(expected));
            Assert.That(IsComplete(result), Is.False);
            Assert.That(Issues(result), Has.Member("The tool cannot tell whether the system has further solutions."));
        }
    }

    [Test]
    public async Task ShowsTheMemberForIndexZeroWhenThereIsOne()
    {
        var family = (await Solve("tan(x) = y and y^2 = 3", "x", "y"))["solutions"]![1]!;
        var withoutZero = (await Solve("sin(1/x) = 0 and y = x", "x", "y"))["solutions"]![0]!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(family["at_index_0"]!["x"]!, "value"), Is.EqualTo("pi / 3"));
            Assert.That(Text(withoutZero, "condition"), Is.EqualTo("not n = 0"));
            Assert.That(withoutZero.AsObject().ContainsKey("at_index_0"), Is.False);
        }
    }

    /// <summary>
    /// The largest systems which the limits let through, or refuse only after a while.
    /// </summary>
    [TestCase("sin(x)^2 = 1/3 and sin(y)^2 = 1/3 and sin(z)^2 = 1/3", "x y z", true)]
    [TestCase("x^3 = x and y^3 = y and z^3 = z and sqrt(x+4) + sqrt(y+4) + sqrt(z+4) = sqrt(u)", "x y z u", true, Description = "MAX_SYSTEM_FUNCTION_STEPS")]
    [TestCase("sqrt(x) + y = 5 and x + sqrt(y) = 7", "x y", true)]
    [TestCase("sin(x+y+z) = 1/3 and sin(x-y+z)^2 = 1/3 and sin(x+y-z)^2 = 1/3", "x y z", true)]
    [TestCase("sqrt(x) - ln(y) = sqrt(2) - ln(1/2) and sqrt(x + y + 5)*sqrt(x + 3*y + 2) = sqrt(165)/2", "x y", false, Description = "MAX_SYSTEM_UNKNOWN_SIZE")]
    [TestCase("cos(3*x + pi/2) = -1 and sin(pi/3 - x - y) + cos(2*x + 2*y + pi/3) = 1/2 - sqrt(3)/2", "x y", false, Description = "MAX_SYSTEM_FUNCTION_SIZE")]
    [TestCase("sqrt(2*x + 3*y + 2) + x - y = sqrt(46) + 12 and e^(x + 1) + sqrt(3*y - x + 2) = sqrt(-2) + e^17", "x y", false, Description = "MAX_EXACT_DIGITS, since the values tried for x and y give e^(10^9).")]
    public async Task StaysWithinItsLimits(string equations, string variables, bool isComplete)
    {
        var started = Stopwatch.GetTimestamp();
        var result = await Solve(equations, variables.Split(' '));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(IsComplete(result), Is.EqualTo(isComplete));

            // On a Mac, all of them take less than 4 seconds. The time budget of the tool would only end them after 20:
            Assert.That(Stopwatch.GetElapsedTime(started), Is.LessThan(TimeSpan.FromSeconds(15)));
        }
    }

    [Test]
    public void RefusesTooManyFamilies()
    {
        const string EQUATIONS = "sin(x)^2 = 1/3 and sin(y)^2 = 1/3 and sin(z)^2 = 1/3 and tan(w)^2 = 1/3 and tan(u)^2 = 1/3 and tan(v)^2 = 1/3";
        Assert.That(async () => await Solve(EQUATIONS, "x", "y", "z", "u", "v", "w"), Throws.TypeOf<MathComputationException>().With.Message.EndsWith("characters together, but at most 20,000 are returned."));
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
            Entity x = random.Next(1, 5);
            Entity y = random.Next(1, 5);
            string[] equations = [..Enumerable.Range(0, 2).Select(_ => EquationWith(random, x, y))];
            var result = await Solve(string.Join(" and ", equations), "x", "y");
            Assert.That(!IsComplete(result) || HasSolution(result, new Dictionary<string, Entity> { ["x"] = x, ["y"] = y }), Is.True, () => $"{string.Join(" and ", equations)} has the solution ({x}, {y}): {result}");
            Assert.That(Text(result, "verification"), Is.Not.EqualTo("failed"), () => string.Join(" and ", equations));
        }
    }

    /// <summary>
    /// An equation with a function of a single value, which holds for some numbers.
    /// </summary>
    private static string EquationWith(Random random, Entity x, Entity y)
    {
        string[] functions = ["sqrt", "ln", "sqrt", "2^", "arctan"];
        string[] inner = ["(x + y)", "(x)", "(2*x + y)", "(x*y)", "(y)"];
        var left = $"{functions[random.Next(functions.Length)]}{inner[random.Next(inner.Length)]} + {random.Next(0, 3)}*x + {random.Next(0, 2)}*y^2";
        return $"{left} = {left.Replace("x", $"({x})").Replace("y", $"({y})")}";
    }
}