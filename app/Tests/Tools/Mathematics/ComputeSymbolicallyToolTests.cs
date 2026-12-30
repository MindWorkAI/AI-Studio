using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using AngouriMath;
using AngouriMath.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks compute_symbolically through the computation service, so it runs with the settings of the tools: explicit
/// parsing, and solving without Newton's method.
/// </summary>
[TestFixture]
public sealed class ComputeSymbolicallyToolTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static Task<JsonObject> Compute(SymbolicOperation operation, string expression, string? variable = null, int order = 1, string? lowerBound = null, string? upperBound = null, string? approach = null, ApproachFrom direction = ApproachFrom.BothSides, Domain? domain = null) =>
        SERVICE.ComputeAsync(token => ComputeSymbolicallyTool.Compute(new SymbolicRequest(operation, expression, variable, order, lowerBound, upperBound, approach, direction, domain), NullLogger.Instance, token));

    private static string Text(JsonObject json, string property) => json[property]!.GetValue<string>();

    private static IEnumerable<string> Issues(JsonObject json) => json["issues"]?.AsArray().Select(issue => issue!.GetValue<string>()) ?? [];

    private static JsonElement Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static string RequestRefusal(string json) => Assert.Throws<ArgumentException>(() => ComputeSymbolicallyTool.ReadRequest(Arguments(json)))!.Message;

    /// <summary>
    /// Writes the solutions of an equation in x as the tool does, for a set of solutions given as text.
    /// </summary>
    private static Task<JsonObject> DescribeSolutions(string equation, string solutions) => SERVICE.ComputeAsync(_ =>
    {
        var statement = MathExpressionReader.Read(equation, "expression");
        var json = new JsonObject();
        var issues = new List<string>();
        ComputeSymbolicallyTool.Solutions(json, issues, new SymbolicResultCheck(Domain.Real, issues, NullLogger.Instance), statement, statement, MathS.Var("x"), MathExpressionReader.Read(solutions, "solutions"));
        json["issues"] = new JsonArray([..issues.Select(issue => JsonValue.Create(issue))]);
        return json;
    });

    private static JsonNode Member(JsonObject json, int index) => json["solutions"]![index]!;

    [Test]
    public async Task SimplifiesAndStatesTheCondition()
    {
        var identity = await Compute(SymbolicOperation.SIMPLIFY, "sin(x)^2 + cos(x)^2");
        var quotient = await Compute(SymbolicOperation.SIMPLIFY, "(x^2 - 1)/(x - 1)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(identity, "result"), Is.EqualTo("1"));
            Assert.That(Text(identity, "verification"), Is.EqualTo("proved"));
            Assert.That(identity["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(quotient, "result"), Is.EqualTo("x + 1"));
            Assert.That(Text(quotient, "condition"), Is.EqualTo("not x - 1 = 0"));
            Assert.That(Text(quotient, "verification"), Is.EqualTo("proved"));
        }
    }

    [Test]
    public async Task ExpandsAndFactors()
    {
        var expanded = await Compute(SymbolicOperation.EXPAND, "(x + 1)^3");
        var unchanged = await Compute(SymbolicOperation.EXPAND, "(x + y + z + w)^60");
        var factored = await Compute(SymbolicOperation.FACTOR, "x^4 - 1");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(expanded, "result"), Is.EqualTo("1 + 3 * x + 3 * x ^ 2 + x ^ 3"));
            Assert.That(Text(expanded, "verification"), Is.EqualTo("proved"));
            Assert.That(Issues(unchanged), Has.Some.StartsWith("The tool left the expression as it is"));
            Assert.That(Text(factored, "result"), Is.EqualTo("(x + 1) * (x - 1) * (x ^ 2 + 1)"));
            Assert.That(Text(factored, "verification"), Is.EqualTo("proved"));
        }
    }

    [Test]
    public async Task DifferentiatesAndChecksEachOrder()
    {
        var product = await Compute(SymbolicOperation.DIFFERENTIATE, "x^2*sin(x)");
        var third = await Compute(SymbolicOperation.DIFFERENTIATE, "x^5", order: 3);
        var parameter = await Compute(SymbolicOperation.DIFFERENTIATE, "a*x^2", "x");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(product, "result"), Is.EqualTo("x ^ 2 * cos(x) + 2 * x * sin(x)"));
            Assert.That(Text(product, "variable"), Is.EqualTo("x"));
            Assert.That(Text(product, "verification"), Is.EqualTo("passed"));
            Assert.That(Text(third, "result"), Is.EqualTo("60 * x ^ 2"));
            Assert.That(third["order"]!.GetValue<int>(), Is.EqualTo(3));
            Assert.That(Text(third, "verification"), Is.EqualTo("passed"));
            Assert.That(Text(parameter, "verification"), Is.EqualTo("passed"));
        }
    }

    [Test]
    public async Task IntegratesWithoutBounds()
    {
        var power = await Compute(SymbolicOperation.INTEGRATE, "x^2");
        var withoutClosedForm = await Compute(SymbolicOperation.INTEGRATE, "sin(sin(x))");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(power, "result"), Is.EqualTo("x ^ 3 / 3 + C"));
            Assert.That(Text(power, "verification"), Is.EqualTo("proved"));
            Assert.That(Issues(power), Has.Member("C stands for any constant."));
            Assert.That(withoutClosedForm["complete"]!.GetValue<bool>(), Is.False);
            Assert.That(Text(withoutClosedForm, "verification"), Is.EqualTo("not_possible"));
            Assert.That(Issues(withoutClosedForm), Has.Member("The tool found no antiderivative in closed form."));
        }
    }

    [TestCase("1/sqrt(1 - x^2)")]
    [TestCase("sqrt(1 - x^2)")]
    [TestCase("1/sqrt(a^2 - x^2)")]
    public async Task ChecksAnAntiderivativeWhereItIsReal(string integrand)
    {
        var result = await Compute(SymbolicOperation.INTEGRATE, integrand, "x");
        Assert.That(Text(result, "verification"), Is.EqualTo("passed"), "Beyond the real numbers, the root and the arcsine take different branches.");
    }

    [Test]
    public async Task IntegratesWithBoundsAndChecksByQuadrature()
    {
        var polynomial = await Compute(SymbolicOperation.INTEGRATE, "x^2", lowerBound: "0", upperBound: "1");
        var arctangent = await Compute(SymbolicOperation.INTEGRATE, "1/(1 + x^2)", lowerBound: "0", upperBound: "+oo");
        var bose = await Compute(SymbolicOperation.INTEGRATE, "x^3/(e^x - 1)", lowerBound: "0", upperBound: "+oo");
        var pole = await Compute(SymbolicOperation.INTEGRATE, "1/x", lowerBound: "-1", upperBound: "1");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(polynomial, "result"), Is.EqualTo("1/3"));
            Assert.That(Text(polynomial, "verification"), Is.EqualTo("passed"));
            Assert.That(Text(arctangent, "result"), Is.EqualTo("pi / 2"));
            Assert.That(Text(arctangent, "verification"), Is.EqualTo("passed"));
            Assert.That(bose["complete"]!.GetValue<bool>(), Is.False, "AngouriMath finds no closed form for pi^4/15.");
            Assert.That(Issues(bose), Has.Member("The tool found no closed form for this integral."));
            Assert.That(Text(pole, "result"), Is.EqualTo("NaN"));
            Assert.That(Issues(pole), Has.Some.StartsWith("The result is NaN: the integral has no value"));
            Assert.That(Text(pole, "verification"), Is.EqualTo("not_possible"));
        }
    }

    [Test]
    public async Task TakesLimits()
    {
        var sinc = await Compute(SymbolicOperation.LIMIT, "sin(x)/x", approach: "0");
        var fromTheRight = await Compute(SymbolicOperation.LIMIT, "1/x", approach: "0", direction: ApproachFrom.Right);
        var fromBothSides = await Compute(SymbolicOperation.LIMIT, "1/x", approach: "0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(sinc, "result"), Is.EqualTo("1"));
            Assert.That(Text(sinc, "direction"), Is.EqualTo("both"));
            Assert.That(Text(sinc, "verification"), Is.EqualTo("not_possible"));
            Assert.That(Text(fromTheRight, "result"), Is.EqualTo("+oo"));
            Assert.That(Text(fromTheRight, "direction"), Is.EqualTo("right"));
            Assert.That(Text(fromBothSides, "result"), Is.EqualTo("NaN"));
            Assert.That(Issues(fromBothSides), Has.Some.StartsWith("The result is NaN, which the tool gives where the limit does not exist"));
        }
    }

    [Test]
    public async Task SolvesAndChecksEverySolution()
    {
        var quadratic = await Compute(SymbolicOperation.SOLVE, "x^2 - 5*x + 6 = 0");
        var complex = await Compute(SymbolicOperation.SOLVE, "x^2 + 1 = 0");
        var periodic = await Compute(SymbolicOperation.SOLVE, "sin(x) = 1/2");
        var withoutEquals = await Compute(SymbolicOperation.SOLVE, "x^2 - 4");
        var tiny = await Compute(SymbolicOperation.SOLVE, "1.5e30*x = 3");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(quadratic["solutions"]!.AsArray().Select(solution => solution!["value"]!.GetValue<string>()), Is.EqualTo(new[] { "2", "3" }));
            Assert.That(tiny["solutions"]![0]!["decimal"]!.GetValue<string>(), Is.EqualTo("2e-30"), "The decimal of a tiny solution keeps its digits, see NumericEvaluator.EvaluateAt.");
            Assert.That(quadratic["solutions"]![0]!["real"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(quadratic, "verification"), Is.EqualTo("proved"));
            Assert.That(complex["solutions"]![0]!["real"]!.GetValue<bool>(), Is.False);
            Assert.That(Text(complex, "verification"), Is.EqualTo("passed"));
            Assert.That(Text(periodic, "verification"), Is.EqualTo("passed"), "The index takes integer values in the check.");
            Assert.That(Member(periodic, 0)["holds_for"]!.GetValue<string>(), Is.EqualTo("every integer n"));
            Assert.That(Member(periodic, 1)["at_index_0"]!["value"]!.GetValue<string>(), Is.EqualTo("5/6 * pi"));
            Assert.That(Issues(withoutEquals), Has.Member("The expression has no '=', so it was solved for expression = 0."));
            Assert.That(withoutEquals["solutions"]!.AsArray(), Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task TellsRealSolutionsFromComplexOnes()
    {
        // The formulas for a cubic and a quartic equation go through complex numbers, also where every solution is real:
        var cubic = await Compute(SymbolicOperation.SOLVE, "x^3 - 3*x + 1 = 0");
        var quartic = await Compute(SymbolicOperation.SOLVE, "x^4 - 10*x^2 + x + 1 = 0");
        var root = await Compute(SymbolicOperation.SOLVE, "x^3 - 2 = 0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(cubic["solutions"]!.AsArray().Select(solution => solution!["real"]!.GetValue<bool>()), Is.EqualTo(new[] { true, true, true }));
            Assert.That(cubic["solutions"]!.AsArray().Select(solution => solution!["decimal"]!.GetValue<string>()), Is.EquivalentTo(new[] { "-1.87938524157182", "0.347296355333861", "1.53208888623796" }), "The references are those of Python's decimal module.");
            Assert.That(quartic["solutions"]!.AsArray().Select(solution => solution!["real"]!.GetValue<bool>()), Is.EqualTo(new[] { true, true, true, true }));
            Assert.That(root["solutions"]!.AsArray().Count(solution => solution!["real"]!.GetValue<bool>()), Is.EqualTo(1), "The other two solutions are complex.");
        }
    }

    /// <summary>
    /// AngouriMath loses solutions of these equations, or invents some, see AngouriMathBehaviorTests.
    /// </summary>
    [TestCase("sin(1/x) = 0", "union({ 1 / (2 * pi * n) provided not n = 0, 1 / (2 * pi * n + pi) }, n in ZZ)")]
    [TestCase("tan(1/x) = 0", "union({ 1 / (pi * n) provided not n = 0 }, n in ZZ)")]
    [TestCase("sin(x/2) = cos(x)", "union({ 4 * pi * n - pi, 5 * pi / 3 + 4 * pi * n, pi / 3 + 4 * pi * n }, n in ZZ)")]
    [TestCase("tan(x)*cos(x) = 0", "union({ pi * n }, n in ZZ)")]
    [TestCase("arcsin(x) = a", "{ sin(a) provided arcsin(sin(a)) = a }")]
    [TestCase("ln(x)*(sin(x) - 1) = 0", "{ 1 } \\/ union({ pi / 2 + 2 * pi * n }, n in ZZ)")]
    public async Task FindsEverySolutionOfAnEquationWithFunctions(string equation, string expected)
    {
        var result = await Compute(SymbolicOperation.SOLVE, equation, "x");
        var members = await SERVICE.ComputeAsync(_ => MathSolutions.MembersOf(MathExpressionReader.Read(Text(result, "result"), "result")));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo(expected));
            Assert.That(members, Has.Count.EqualTo(result["solutions"]!.AsArray().Count), "The set can be taken apart again.");
            Assert.That(result["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
            Assert.That(Issues(result), Is.Empty);
        }
    }

    /// <summary>
    /// A power of zero is 1 wherever its base is not 0, and 0^0 has no value.
    /// </summary>
    [TestCase("x^0 = 1", "{ p_1 provided not p_1 = 0 }", "passed")]
    [TestCase("x^0 + x = 1", "{  }", "not_possible", Description = "There is no solution to check.")]
    [TestCase("x^0 + x = 3", "{ 2 }", "proved")]
    [TestCase("x^(1 - 1) + x = 1", "{  }", "not_possible")]
    [TestCase("x^2 - 3*x + 2*x^0 = 0", "{ 1, 2 }", "proved")]
    [TestCase("sin(x)*x^0 = 0", "union({ 2 * pi * n provided not n = 0, pi + 2 * pi * n }, n in ZZ)", "passed")]
    [TestCase("x^0*e^x = 1", "union({ 2 * i * pi * n provided not n = 0 }, n in ZZ)", "passed")]
    public async Task SolvesAnEquationWithAPowerOfZero(string equation, string expected, string verification)
    {
        var result = await Compute(SymbolicOperation.SOLVE, equation, "x");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "result"), Is.EqualTo(expected));
            Assert.That(result["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo(verification));
        }
    }

    /// <summary>
    /// A power of zero is no function, so a polynomial without a formula for its roots still gets its decimals.
    /// </summary>
    [Test]
    public async Task SolvesAPolynomialWithAPowerOfZero()
    {
        var result = await Compute(SymbolicOperation.SOLVE, "x^5 + 3*x + x^0 = 0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(Member(result, 0).AsObject(), "root_of"), Is.EqualTo("x ^ 5 + 3 * x + 1"));
            Assert.That(Member(result, 0)["decimals"]!.AsArray(), Has.Count.EqualTo(5));
            Assert.That(result["complete"]!.GetValue<bool>(), Is.True);
        }
    }

    [Test]
    public async Task NamesTheConditionOfASolutionApart()
    {
        var family = Member(await Compute(SymbolicOperation.SOLVE, "sin(1/x) = 0"), 0).AsObject();
        var given = await Compute(SymbolicOperation.SOLVE, "sin(b*x) = 0", "x");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(family, "value"), Is.EqualTo("1 / (2 * pi * n)"));
            Assert.That(Text(family, "condition"), Is.EqualTo("not n = 0"));
            Assert.That(family.ContainsKey("at_index_0"), Is.False, "There is no solution for the index 0.");
            Assert.That(Text(given, "condition"), Is.EqualTo("not b = 0"));
            Assert.That(Issues(given), Is.EqualTo(new[] { "For values which violate the condition, there can be no solution, or further ones." }));
        }
    }

    [Test]
    public async Task SaysThatEveryNumberIsASolution()
    {
        var identity = await Compute(SymbolicOperation.SOLVE, "sin(x)^2 + cos(x)^2 = 1");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(identity, "result"), Is.EqualTo("{ p_1 }"));
            Assert.That(Text(identity, "verification"), Is.EqualTo("proved"));
            Assert.That(Issues(identity), Is.EqualTo(new[] { "p_1 stands for any number." }));
        }
    }

    /// <summary>
    /// What the solver for systems cannot decide goes to AngouriMath, which may lose solutions without a word.
    /// </summary>
    [Test]
    public async Task SaysWhenAnEquationWithFunctionsMayHaveFurtherSolutions()
    {
        const string FURTHER = "The tool cannot tell whether the equation has further solutions.";
        var angles = await Compute(SymbolicOperation.SOLVE, "sin(3*x) = sin(x)");
        var impossible = await Compute(SymbolicOperation.SOLVE, "sin(x)^2 + cos(x)^2 = 2");
        var none = await Compute(SymbolicOperation.SOLVE, "e^x = 0");
        var polynomial = await Compute(SymbolicOperation.SOLVE, "x^2 = sin(a)", "x");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(angles["solutions"]!.AsArray(), Has.Count.EqualTo(6));
            Assert.That(Text(angles, "verification"), Is.EqualTo("passed"));
            Assert.That(Issues(angles), Is.EqualTo(new[] { FURTHER }));
            Assert.That(impossible["complete"]!.GetValue<bool>(), Is.False, "Finding none proves nothing.");
            Assert.That(Issues(impossible), Has.None.EqualTo("There is no solution."));
            Assert.That(none["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(none, "verification"), Is.EqualTo("proved"));
            Assert.That(Issues(none), Is.EqualTo(new[] { "There is no solution." }));
            Assert.That(Issues(polynomial), Has.None.EqualTo(FURTHER), "The equation is a polynomial of x.");
        }
    }

    [Test]
    public async Task ListsAndChecksTheMembersOfAFamilyOfSolutions()
    {
        var periodic = await DescribeSolutions("sin(x) = 1/2", "union({ pi/6 + 2*pi*n, pi - pi/6 + 2*pi*n }, n in ZZ)");
        var exponential = await DescribeSolutions("2^x = 5", "union({ log(2, 5) + 2*pi*i*n/ln(2) }, n in ZZ)");
        var wrong = await DescribeSolutions("sin(x) = 1/2", "union({ pi/5 + 2*pi*n }, n in ZZ)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(periodic["solutions"]!.AsArray(), Has.Count.EqualTo(2));
            Assert.That(Member(periodic, 0)["holds_for"]!.GetValue<string>(), Is.EqualTo("every integer n"));
            Assert.That(Member(periodic, 0)["at_index_0"]!["value"]!.GetValue<string>(), Is.EqualTo("pi / 6"));
            Assert.That(Member(periodic, 0)["at_index_0"]!["decimal"]!.GetValue<string>(), Does.StartWith("0.52359877559"));
            Assert.That(Member(periodic, 0)["at_index_0"]!["real"]!.GetValue<bool>(), Is.True);
            Assert.That(Member(periodic, 0).AsObject().ContainsKey("decimal"), Is.False, "A member with an index has no single value.");
            Assert.That(Text(periodic, "verification"), Is.EqualTo("passed"), "The index takes integer values in the check.");
            Assert.That(periodic["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(Member(exponential, 0)["at_index_0"]!["decimal"]!.GetValue<string>(), Does.StartWith("2.32192809488"), "The solution for the index 0 is the real one, which a model needs most.");
            Assert.That(Text(exponential, "verification"), Is.EqualTo("passed"));
            Assert.That(Text(wrong, "verification"), Is.EqualTo("failed"));
        }
    }

    [Test]
    public async Task GivesTheRealSolutionOfAnExponentialEquation()
    {
        // The decimals are those of Python's decimal module, to 15 significant digits:
        var power = await Compute(SymbolicOperation.SOLVE, "2^x = 5");
        var doubling = await Compute(SymbolicOperation.SOLVE, "1.05^x = 2");
        var lambert = await Compute(SymbolicOperation.SOLVE, "x*e^x = 2");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Member(power, 0)["at_index_0"]!["decimal"]!.GetValue<string>(), Is.EqualTo("2.32192809488736"));
            Assert.That(Text(power, "verification"), Is.EqualTo("passed"));
            Assert.That(Member(doubling, 0)["at_index_0"]!["decimal"]!.GetValue<string>(), Is.EqualTo("14.2066990828905"), "The years in which 5 % interest doubles a sum.");
            Assert.That(Member(doubling, 0)["at_index_0"]!["real"]!.GetValue<bool>(), Is.True);
            Assert.That(Member(lambert, 0)["at_index_0"]!["value"]!.GetValue<string>(), Is.EqualTo("lambertw(2)"));
            Assert.That(Member(lambert, 0)["at_index_0"]!["decimal"]!.GetValue<string>(), Is.EqualTo("0.852605502013725"));
            Assert.That(Text(lambert, "verification"), Is.EqualTo("passed"));
        }
    }

    [Test]
    public async Task GivesSolutionsCalculateTakes()
    {
        foreach (var equation in new[] { "2^x = 5", "x*e^x = 2", "sin(x) = 1/2" })
        {
            var solution = Member(await Compute(SymbolicOperation.SOLVE, equation), 0)["at_index_0"]!;
            var value = await SERVICE.ComputeAsync(token => CalculateTool.Calculate(solution["value"]!.GetValue<string>(), 15, token));
            Assert.That(value["decimal"]!.GetValue<string>(), Is.EqualTo(solution["decimal"]!.GetValue<string>()), equation);
        }
    }

    [Test]
    public async Task ChecksAnAntiderivativeFarLargerThanTheIntegrand()
    {
        // The antiderivative -gamma(41, x) is about 40!, its derivative x^40 * e^(-x) about 1e-9:
        var integrated = await Compute(SymbolicOperation.INTEGRATE, "x^40*e^(-x)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(integrated, "result"), Is.EqualTo("-gamma(41, x) + C"));
            Assert.That(Text(integrated, "verification"), Is.EqualTo("proved"));
        }
    }

    [Test]
    public async Task ChecksNoSamplePointWhichCouldNotBeStopped()
    {
        // At x = 0.61, z is 6,100, the factorial that of 610,000, and the power a fraction of 378,000 digits; each
        // would take seconds or minutes without a way to stop it:
        var incompleteGamma = await Compute(SymbolicOperation.SIMPLIFY, "gamma(1/2, 10000*x)");
        var factorial = await Compute(SymbolicOperation.SIMPLIFY, "(10^6*x)!");
        var derivative = await Compute(SymbolicOperation.DIFFERENTIATE, "(10^6*x)!", "x");
        var power = await Compute(SymbolicOperation.SIMPLIFY, "x^100000 + 1");

        // The terms of the expansion each have a few hundred digits, which is no reason to leave a point out:
        var expansion = await Compute(SymbolicOperation.EXPAND, "(x + 1)^200");
        var smallerFactorial = await Compute(SymbolicOperation.SIMPLIFY, "(1000*x)!");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(incompleteGamma, "verification"), Is.EqualTo("not_possible"));
            Assert.That(Text(factorial, "verification"), Is.EqualTo("not_possible"));
            Assert.That(Text(derivative, "verification"), Is.EqualTo("not_possible"));
            Assert.That(Text(power, "verification"), Is.EqualTo("proved"), "A proof needs no such point.");
            Assert.That(Text(expansion, "verification"), Is.EqualTo("passed"), "The proof would compute too many digits.");
            Assert.That(Text(smallerFactorial, "verification"), Is.EqualTo("proved"));
        }
    }

    [Test]
    public async Task AnswersWhatRanPastTheBudgetBefore()
    {
        // Each of these took the whole budget of 10 seconds with version 2.6.0:
        var mixedBases = await Compute(SymbolicOperation.SOLVE, "(-2)^x + 4^x = 0");
        var quintic = await Compute(SymbolicOperation.SOLVE, "x^5 + x - sqrt(2) = 0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(mixedBases["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(mixedBases, "verification"), Is.EqualTo("passed"));
            Assert.That(quintic["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(RealDecimals(Member(quintic, 0)), Is.EqualTo(["0.881616566589866"]));
        }
    }

    [Test]
    public async Task GivesDecimalsForRootsWithoutAFormula()
    {
        var json = await Compute(SymbolicOperation.SOLVE, "x^5 + 3*x + 1 = 0");
        var roots = json["solutions"]!.AsArray().Single()!.AsObject();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(json, "result"), Is.EqualTo("{ x : x ^ 5 + 3 * x + 1 = 0 }"));
            Assert.That(json["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(json, "verification"), Is.EqualTo("proved"));
            Assert.That(Issues(json), Is.Empty);
            Assert.That(roots.Select(property => property.Key), Is.EqualTo(["root_of", "root_of_latex", "decimals"]));
            Assert.That(Text(roots, "root_of"), Is.EqualTo("x ^ 5 + 3 * x + 1"));
            Assert.That(Text(roots, "root_of_latex"), Is.EqualTo("{x}^{5}+3 x+1"));
            Assert.That(roots["decimals"]!.AsArray().Select(root => root!.GetValue<string>()), Is.EqualTo([
                "-0.839072433066608 - 0.943851550132862i",
                "-0.839072433066608 + 0.943851550132862i",
                "-0.331989029584509",
                "1.00506694785886 - 0.937259156692892i",
                "1.00506694785886 + 0.937259156692892i",
            ]));
        }
    }

    /// <summary>
    /// The solutions with a value come first, each with an entry of its own.
    /// </summary>
    [TestCase("x*(x^5 + 3*x + 1) = 0", "{ 0 } \\/ { x : x ^ 5 + 3 * x + 1 = 0 }", "0")]
    [TestCase("(x - a)*(x^5 + 3*x + 1) = 0", "{ a } \\/ { x : x ^ 5 + 3 * x + 1 = 0 }", "a")]
    [TestCase("(x^2 - 2)*(x^5 + 3*x + 1)^2 = 0", "{ -sqrt(2), sqrt(2) } \\/ { x : x ^ 5 + 3 * x + 1 = 0 }", "-sqrt(2)", "sqrt(2)")]
    [TestCase("(x^5 + 3*x + 1)/(x - 1) = 0", "{ x : x ^ 5 + 3 * x + 1 = 0 }")]
    [TestCase("(x^5 + 3*x + 1)*(x - 1)/(x - 1) = 0", "{ x : x ^ 5 + 3 * x + 1 = 0 }")]
    public async Task SeparatesRootsWithoutAFormulaFromTheOthers(string equation, string result, params string[] values)
    {
        var json = await Compute(SymbolicOperation.SOLVE, equation, "x");
        var solutions = json["solutions"]!.AsArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(json, "result"), Is.EqualTo(result));
            Assert.That(json["complete"]!.GetValue<bool>(), Is.True);
            Assert.That(solutions.SkipLast(1).Select(solution => solution!["value"]!.GetValue<string>()), Is.EqualTo(values));
            Assert.That(RealDecimals(solutions[^1]!), Is.EqualTo(["-0.331989029584509"]));
        }
    }

    [Test]
    public async Task SaysWhereRootsWithoutAFormulaAreTheSolutions()
    {
        var json = await Compute(SymbolicOperation.SOLVE, "a*(x^5 + 3*x + 1) = 0", "x");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(json, "condition"), Is.EqualTo("not a = 0"));
            Assert.That(RealDecimals(Member(json, 0)), Is.EqualTo(["-0.331989029584509"]));
            Assert.That(Issues(json), Is.EqualTo(["For values which violate the condition, there can be no solution, or further ones."]));
        }
    }

    /// <summary>
    /// The interest rate of a series of payments. AngouriMath alone takes seconds for it, or runs into the time limit.
    /// </summary>
    [TestCase(5, "0.0619322826815172")]
    [TestCase(20, "0.0541546716978925")]
    [TestCase(60, "0.0527646357385554")]
    public async Task FindsTheYieldOfABond(int years, string yield)
    {
        var payments = string.Join(" + ", Enumerable.Range(1, years).Select(year => $"{(year == years ? 1050 : 50)}/(1 + x)^{year}"));
        var ofPayments = await Compute(SymbolicOperation.SOLVE, $"{payments} = 950");
        var ofFormula = await Compute(SymbolicOperation.SOLVE, $"950 = 50*(1 - (1 + x)^(-{years}))/x + 1000/(1 + x)^{years}");
        using (Assert.EnterMultipleScope())
        {
            foreach (var json in new[] { ofPayments, ofFormula })
            {
                Assert.That(json["complete"]!.GetValue<bool>(), Is.True);
                Assert.That(json["solutions"]!.AsArray().SelectMany(solution => RealDecimals(solution!)), Has.Member(yield));
            }
        }
    }

    /// <summary>
    /// The answer to an equation whose solutions have formulas is the same as ever.
    /// </summary>
    [TestCase("x^2 = 2", "{ sqrt(2), -sqrt(2) }", 2)]
    [TestCase("x^4 - 5*x^2 + 6 = 0", null, 4)]
    [TestCase("x^12 - 3*x^6 + 1 = 0", null, 12)]
    [TestCase("1000/(1 + x)^10 = 500", null, 10)]
    [TestCase("100/(1 + x)^5 + 100/(1 + x)^10 = 120", null, 10)]
    [TestCase("((x + 1)/(x - 1))^5 = 2", null, 5)]
    [TestCase("1/x + 1/x^2 + 1/x^3 + 1/x^4 + 1/x^5 = 5", null, 5)]
    public async Task PrefersFormulas(string equation, string? result, int solutions)
    {
        var json = await Compute(SymbolicOperation.SOLVE, equation);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json["solutions"]!.AsArray().Count(solution => solution!["value"] is not null), Is.EqualTo(solutions));
            if (result is not null)
                Assert.That(Text(json, "result"), Is.EqualTo(result));
        }
    }

    /// <summary>
    /// The decimals of the real roots of a polynomial without a formula.
    /// </summary>
    private static IEnumerable<string> RealDecimals(JsonNode solution) => solution["decimals"]!.AsArray().Select(root => root!.GetValue<string>()).Where(root => !root.EndsWith('i'));

    [Test]
    public async Task TakesFamiliesOfSolutionsApart()
    {
        var withoutZero = await DescribeSolutions("sin(x)/x = 0", "union({ pi*n }, n in ZZ \\ { 0 })");
        var nested = await DescribeSolutions("e^(sin(x)) = 1", "union(union({ arcsin(2*pi*i*n) + 2*pi*m, pi - arcsin(2*pi*i*n) + 2*pi*m }, m in ZZ), n in ZZ)");
        var joined = await DescribeSolutions("sin(x)*(x - 7) = 0", "{ 7 } \\/ union({ pi*n }, n in ZZ)");
        var unsolved = await DescribeSolutions("sin(x) = x^5", "{ x : sin(x) = x^5 } \\/ union({ pi*n }, n in ZZ)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Member(withoutZero, 0)["holds_for"]!.GetValue<string>(), Does.StartWith("every n in ZZ"));
            Assert.That(Member(withoutZero, 0).AsObject().ContainsKey("at_index_0"), Is.False, "0 is not among the values of the index.");
            Assert.That(Text(withoutZero, "verification"), Is.EqualTo("passed"), "At 0, the index would take a value without a solution.");
            Assert.That(Member(nested, 0)["holds_for"]!.GetValue<string>(), Is.EqualTo("every integer n and every integer m"), "The outer index comes first.");
            Assert.That(Member(nested, 0)["at_index_0"]!["value"]!.GetValue<string>(), Is.EqualTo("0"));
            Assert.That(Text(nested, "verification"), Is.EqualTo("passed"));
            Assert.That(joined["solutions"]!.AsArray(), Has.Count.EqualTo(2));
            Assert.That(Member(joined, 0).AsObject().ContainsKey("holds_for"), Is.False);
            Assert.That(Member(joined, 1)["holds_for"]!.GetValue<string>(), Is.EqualTo("every integer n"));
            Assert.That(Text(joined, "verification"), Is.EqualTo("passed"));
            Assert.That(unsolved["complete"]!.GetValue<bool>(), Is.False, "A part without a closed form leaves the solutions incomplete.");
            Assert.That(unsolved.ContainsKey("solutions"), Is.False);
        }
    }

    [Test]
    public async Task ProvesItsResultsOverTheRealNumbers()
    {
        var antiderivative = await Compute(SymbolicOperation.INTEGRATE, "x*e^x");
        var formula = await Compute(SymbolicOperation.SOLVE, "p*V = n*R*T", "T");
        var roots = await Compute(SymbolicOperation.SOLVE, "x^2 = 2");
        var complex = await Compute(SymbolicOperation.SOLVE, "x^4 = 16");
        var family = await Compute(SymbolicOperation.SOLVE, "2^x = 5");
        var addition = await Compute(SymbolicOperation.EXPAND, "sin(x + y)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(antiderivative, "verification"), Is.EqualTo("proved"));
            Assert.That(Text(formula, "verification"), Is.EqualTo("proved"));
            Assert.That(Text(roots, "verification"), Is.EqualTo("passed"), "That sqrt(2)^2 = 2 takes a rule with conditions.");
            Assert.That(Text(complex, "verification"), Is.EqualTo("passed"), "Two solutions are proved, but two are complex.");
            Assert.That(Text(family, "verification"), Is.EqualTo("passed"));
            Assert.That(Text(addition, "verification"), Is.EqualTo("passed"), "The rule holds, but the tool cannot say so.");
            Assert.That(Issues(addition), Is.Empty);
        }
    }

    [Test]
    public async Task ProvesAFamilyOfSolutionsOnlyForAnyNumber()
    {
        var family = await DescribeSolutions("x - x = 0", "union({ n/2 }, n in ZZ)");
        var restricted = await DescribeSolutions("sin(pi*x) = 0", "union({ n }, n in ZZ)");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(family, "verification"), Is.EqualTo("proved"));
            Assert.That(Text(restricted, "verification"), Is.EqualTo("passed"), "It holds for integers only, so a fraction must not refute it.");
            Assert.That(Issues(restricted), Is.Empty);
        }
    }

    [Test]
    public async Task SaysWhereAResultFails()
    {
        var kepler = await Compute(SymbolicOperation.SOLVE, "x^(3/2) = a", "x");
        var arcsine = await DescribeSolutions("arcsin(x) = a", "{ sin(a) }");
        var wrong = await DescribeSolutions("x^2 = 5*x - 6", "{ 2, 4 }");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(kepler, "verification"), Is.EqualTo("failed"));
            Assert.That(Issues(kepler).First(), Is.EqualTo("Solution 1 does not hold for a = -3/7: there, the left side of the equation is 0.428571428571429, and the right side -0.428571428571429. It does hold at all positive values the tool compared."));
            Assert.That(Text(arcsine, "verification"), Is.EqualTo("failed"));
            Assert.That(Issues(arcsine).Single(), Does.StartWith("Solution 1 does not hold for a = ").And.Not.Contain("positive"), "Beyond pi/2, no positive value is a solution either.");
            Assert.That(Text(wrong, "verification"), Is.EqualTo("failed"));
            Assert.That(Issues(wrong).Single(), Is.EqualTo("Solution 2 does not hold: the left side of the equation is 16, and the right side 14."));
        }
    }

    [Test]
    public async Task ChecksManySolutionsWithinItsTime()
    {
        var product = string.Join("*", Enumerable.Range(2, 20).Select(number => $"(x^2 - {number}*a)"));
        var result = await Compute(SymbolicOperation.SOLVE, $"{product} = 0", "x");
        var tooMany = await Compute(SymbolicOperation.SOLVE, $"{string.Join("*", Enumerable.Range(1, 150).Select(number => $"(x - {number})"))} = 0");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(tooMany["solutions"]!.AsArray(), Has.Count.EqualTo(150));
            Assert.That(Text(tooMany, "verification"), Is.EqualTo("not_possible"));
            Assert.That(Issues(tooMany).Single(), Does.Match("^The tool did not check the solutions from number [0-9]+ on, since there are too many\\.$"), "The size decides, never the time, so that the answer is the same on every computer.");
            Assert.That(result["solutions"]!.AsArray(), Has.Count.EqualTo(40));
            Assert.That(Text(result, "verification"), Is.EqualTo("passed"));
        }
    }

    [Test]
    public async Task NamesWhereATransformationOrAnAntiderivativeFails()
    {
        var x = MathS.Var("x");
        var issues = new List<string>();
        var outcomes = await SERVICE.ComputeAsync(_ =>
        {
            var check = new SymbolicResultCheck(Domain.Real, issues, NullLogger.Instance);
            return new[]
            {
                check.IsEqual(MathExpressionReader.Read("sqrt(x^2)", "expression"), MathExpressionReader.Read("x", "result")),
                check.IsAntiderivative(MathExpressionReader.Read("x^3/3 + x", "result"), MathExpressionReader.Read("x^2", "expression"), x),
                check.IsAntiderivative(MathExpressionReader.Read("x^3/3 + C", "result"), MathExpressionReader.Read("x^2", "expression"), x),
                check.IsEqual(MathExpressionReader.Read("sqrt(-x)*sqrt(-x - 1)", "expression"), MathExpressionReader.Read("sqrt(x^2 + x)", "result")),
            };
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outcomes, Is.EqualTo(new[] { SymbolicVerification.FAILED, SymbolicVerification.FAILED, SymbolicVerification.PROVED, SymbolicVerification.PASSED }), "The last one differs only where its left side is not real.");
            Assert.That(issues, Has.Count.EqualTo(2));
            Assert.That(issues[0], Does.StartWith("The result does not hold for x = -").And.EndWith("It does hold at all positive values the tool compared."));
            Assert.That(issues[1], Does.StartWith("The result does not hold for x = ").And.Contain("the derivative of the result"));
        }
    }

    [Test]
    public async Task WorksWithSumsAndDivisors()
    {
        var gauss = await Compute(SymbolicOperation.SOLVE, "sum(k, k, 1, n) = 55", "n");
        var derivative = await Compute(SymbolicOperation.DIFFERENTIATE, "sum(k*x^k, k, 1, 3)", "x");
        var divisor = await Compute(SymbolicOperation.SIMPLIFY, "gcd(12, 18) * x");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(gauss["solutions"]!.AsArray().Select(solution => solution!["value"]!.GetValue<string>()), Is.EqualTo(new[] { "10" }), "The closed form holds for n >= 0 only, so -11 is no solution.");
            Assert.That(Text(gauss, "verification"), Is.EqualTo("passed"));
            Assert.That(Text(derivative, "result"), Is.EqualTo("1 + 4 * x + 9 * x ^ 2"));
            Assert.That(Text(derivative, "verification"), Is.EqualTo("passed"));
            Assert.That(Text(divisor, "result"), Is.EqualTo("6 * x"));
        }
    }

    [Test]
    public async Task SaysWhenThereIsNoSolutionInClosedForm()
    {
        var withVariable = await Compute(SymbolicOperation.SOLVE, "x^5 + a*x + 1 = 0", "x");
        var tooLarge = await Compute(SymbolicOperation.SOLVE, "x^101 - x - 1 = 0");
        var withFunction = await Compute(SymbolicOperation.SOLVE, "e^x = 3*x");
        var none = await Compute(SymbolicOperation.SOLVE, "x + 1 = x");
        var inequality = await Compute(SymbolicOperation.SOLVE, "x^2 < 4");
        using (Assert.EnterMultipleScope())
        {
            foreach (var json in new[] { withVariable, tooLarge, withFunction })
            {
                Assert.That(json["complete"]!.GetValue<bool>(), Is.False, Text(json, "expression"));
                Assert.That(json.ContainsKey("solutions"), Is.False, Text(json, "expression"));
                Assert.That(Text(json, "verification"), Is.EqualTo("not_possible"), Text(json, "expression"));
                Assert.That(Issues(json), Is.EqualTo(["The tool found no solution in closed form; the result restates the equation as a set."]), Text(json, "expression"));
            }

            Assert.That(none["solutions"]!.AsArray(), Is.Empty);
            Assert.That(Issues(none), Has.Member("There is no solution."));
            Assert.That(Text(inequality, "result"), Is.EqualTo("(-2; 2)"));
            Assert.That(inequality.ContainsKey("solutions"), Is.False);
        }
    }

    [Test]
    public void RefusesWhatTheOperationCannotTake()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(async () => await Compute(SymbolicOperation.SIMPLIFY, "x = 2"), Throws.InstanceOf<MathComputationException>().With.Message.EqualTo("Argument 'expression' is a statement, such as an equation or a comparison, which only the operations 'solve', 'check_identity', and 'solve_system' take."));
            Assert.That(async () => await Compute(SymbolicOperation.DIFFERENTIATE, "a*x^2"), Throws.InstanceOf<MathComputationException>().With.Message.EqualTo("Argument 'expression' has the variables a, x, so argument 'variable' has to say which one to differentiate by."));
            Assert.That(async () => await Compute(SymbolicOperation.INTEGRATE, "2"), Throws.InstanceOf<MathComputationException>().With.Message.EqualTo("Argument 'expression' has no variable to integrate over."));
            Assert.That(async () => await Compute(SymbolicOperation.SOLVE, "x^2 = 2", "pi"), Throws.InstanceOf<MathComputationException>().With.Message.EqualTo("Argument 'variable' must name a variable, such as x, but was 'pi'."));
            Assert.That(async () => await Compute(SymbolicOperation.EXPAND, "(x + y)^500"), Throws.InstanceOf<MathComputationException>().With.Message.Contains("raises a sum to the power of 500"));
        }
    }

    [Test]
    public void RefusesArgumentsTheOperationDoesNotUse()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RequestRefusal("""{"operation": "simplify", "expression": "x", "variable": "x"}"""), Is.EqualTo("Argument 'variable' is not used by the operation 'simplify'. Leave it out."));
            Assert.That(RequestRefusal("""{"operation": "integrate", "expression": "x", "order": 2}"""), Is.EqualTo("Argument 'order' is not used by the operation 'integrate'. Leave it out."));
            Assert.That(RequestRefusal("""{"operation": "integrate", "expression": "x", "lower_bound": "0"}"""), Is.EqualTo("Argument 'lower_bound' needs argument 'upper_bound' as well, since a definite integral has two bounds. Leave both out for an antiderivative."));
            Assert.That(RequestRefusal("""{"operation": "limit", "expression": "1/x"}"""), Does.StartWith("Argument 'approach' is required for the operation 'limit'"));
            Assert.That(RequestRefusal("""{"operation": "solve", "expression": "x = 1", "direction": "left"}"""), Is.EqualTo("Argument 'direction' is not used by the operation 'solve'. Leave it out."));
            Assert.That(RequestRefusal("""{"operation": "differentiate", "expression": "x", "order": 11}"""), Is.EqualTo("Argument 'order' must be at most 10, but was 11. Leave it out for the first derivative."));
            Assert.That(RequestRefusal("""{"operation": "simplify", "expression": "x", "domain": "real"}"""), Is.EqualTo("Argument 'domain' is not used by the operation 'simplify'. Leave it out."));
            Assert.That(RequestRefusal("""{"operation": "check_identity", "expression": "x = x"}"""), Is.EqualTo("Argument 'domain' is required for the operation 'check_identity': it says whether the variables stand for real or for complex numbers."));
            Assert.That(RequestRefusal("""{"operation": "check_identity", "expression": "x = x", "domain": "real", "variable": "x"}"""), Is.EqualTo("Argument 'variable' is not used by the operation 'check_identity'. Leave it out."));
            Assert.That(RequestRefusal("""{"operation": "derive", "expression": "x"}"""), Is.EqualTo("Argument 'operation' must be one of simplify, expand, factor, differentiate, integrate, limit, solve, check_identity, solve_system, but was 'derive'."));
        }
    }

    [TestCase("(x + 1)^2 = x^2 + 2*x + 1", "proved", null)]
    [TestCase("(x^2 - 1)/(x - 1) = x + 1", "proved", "not x - 1 = 0")]
    [TestCase("sin(x)^2 + cos(x)^2 = 1", "proved", null)]
    [TestCase("0.1 + 0.2 = 3/10", "proved", null)]
    public async Task ProvesAnIdentity(string equation, string identity, string? condition)
    {
        var result = await Compute(SymbolicOperation.CHECK_IDENTITY, equation, domain: Domain.Real);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(result, "operation"), Is.EqualTo("check_identity"));
            Assert.That(Text(result, "domain"), Is.EqualTo("real"));
            Assert.That(Text(result, "identity"), Is.EqualTo(identity));
            Assert.That(result["condition"]?.GetValue<string>(), Is.EqualTo(condition), "A proof holds wherever both sides have a value.");
            Assert.That(Issues(result), Is.Empty);
            Assert.That(result.ContainsKey("numerically_equal"), Is.False);
        }
    }

    [Test]
    public async Task SaysWhenAProofUsedRulesWithConditions()
    {
        var doubleAngle = await Compute(SymbolicOperation.CHECK_IDENTITY, "sin(2*x) = 2*sin(x)*cos(x)", domain: Domain.Real);
        var roots = await Compute(SymbolicOperation.CHECK_IDENTITY, "sqrt(2)*sqrt(3) = sqrt(6)", domain: Domain.Real);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(doubleAngle, "identity"), Is.EqualTo("proved_under_conditions"));
            Assert.That(Issues(doubleAngle).Single(), Does.StartWith("The proof used rules which hold only under conditions"));
            Assert.That(Text(roots, "identity"), Is.EqualTo("proved_under_conditions"), "It takes expressions without variables as well.");
        }
    }

    [Test]
    public async Task RefutesAnIdentityWithACounterexample()
    {
        var root = await Compute(SymbolicOperation.CHECK_IDENTITY, "sqrt(x^2) = x", domain: Domain.Real);
        var numbers = await Compute(SymbolicOperation.CHECK_IDENTITY, "pi^4/15 = 6.4939394022668", domain: Domain.Real);
        var close = await Compute(SymbolicOperation.CHECK_IDENTITY, "x = x + 10^(-20)", domain: Domain.Real);
        var point = MathExpressionReader.Read(root["counterexample"]!["x"]!.GetValue<string>(), "x").Evaled;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(root, "identity"), Is.EqualTo("refuted"));
            Assert.That((point as Entity.Number.Real)?.EDecimal.IsNegative, Is.True, "It fails for negative numbers only.");
            Assert.That(Text(root, "right"), Is.EqualTo("-" + Text(root, "left")));
            Assert.That(root.ContainsKey("condition"), Is.False);
            Assert.That(Text(numbers, "identity"), Is.EqualTo("refuted"));
            Assert.That(numbers.ContainsKey("counterexample"), Is.False, "Without variables, there is no point to name.");
            Assert.That(Text(numbers, "left"), Is.EqualTo("6.49393940226683"));
            Assert.That(Text(numbers, "right"), Is.EqualTo("6.4939394022668"));
            Assert.That(Text(close, "left"), Is.Not.EqualTo(Text(close, "right")), "The values get as many digits as it takes to see that they differ.");
        }
    }

    [Test]
    public async Task LeavesAnIdentityUndecided()
    {
        var logarithm = await Compute(SymbolicOperation.CHECK_IDENTITY, "ln(x^2) = 2*ln(x)", domain: Domain.Real);
        var integral = await Compute(SymbolicOperation.CHECK_IDENTITY, "integral(1/x^2, x, -1, 1) = -2", domain: Domain.Real);
        var nothing = await Compute(SymbolicOperation.CHECK_IDENTITY, "1/0 = 1/0", domain: Domain.Real);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(logarithm, "identity"), Is.EqualTo("undecided"));
            Assert.That(logarithm["numerically_equal"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(logarithm, "condition"), Does.Contain("x > 0"));
            Assert.That(Issues(logarithm).Single(), Does.StartWith("The tool found neither a proof nor a counterexample. Both sides agree"));
            Assert.That(Text(integral, "identity"), Is.EqualTo("undecided"), "The integral diverges, but the difference of the antiderivative at the bounds is -2.");
            Assert.That(integral.ContainsKey("numerically_equal"), Is.False);
            Assert.That(Text(nothing, "identity"), Is.EqualTo("undecided"));
            Assert.That(Issues(nothing), Has.Member("There is no point at which both sides have a value."));
        }
    }

    [Test]
    public async Task TellsRealFromComplexNumbers()
    {
        var real = await Compute(SymbolicOperation.CHECK_IDENTITY, "sqrt(x^2) = abs(x)", domain: Domain.Real);
        var complex = await Compute(SymbolicOperation.CHECK_IDENTITY, "sqrt(x^2) = abs(x)", domain: Domain.Complex);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(real, "identity"), Is.Not.EqualTo("refuted"));
            Assert.That(Text(complex, "domain"), Is.EqualTo("complex"));
            Assert.That(Text(complex, "identity"), Is.EqualTo("refuted"));
        }
    }

    [TestCase("x + 1")]
    [TestCase("x < 2")]
    [TestCase("x = 1 and y < 2")]
    [TestCase("(x < 1) = (x > 2)")]
    public void AnIdentityIsASingleEquation(string expression) => Assert.That(async () => await Compute(SymbolicOperation.CHECK_IDENTITY, expression, domain: Domain.Real), Throws.InstanceOf<MathComputationException>().With.Message.EqualTo("Argument 'expression' is not a single equation, such as (x + 1)^2 = x^2 + 2*x + 1, which the operation 'check_identity' takes."));

    [Test]
    public void ReadsTheDomainOfAnIdentity()
    {
        var real = ComputeSymbolicallyTool.ReadRequest(Arguments("""{"operation": "check_identity", "expression": "x = x", "domain": "real"}"""));
        var complex = ComputeSymbolicallyTool.ReadRequest(Arguments("""{"operation": "check_identity", "expression": "x = x", "domain": "complex"}"""));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(real.Domain, Is.EqualTo(Domain.Real));
            Assert.That(complex.Domain, Is.EqualTo(Domain.Complex));
        }
    }

    [Test]
    public void ReadsTheArgumentsOfALimit()
    {
        var request = ComputeSymbolicallyTool.ReadRequest(Arguments("""{"operation": "limit", "expression": "1/x", "variable": null, "approach": "0", "direction": "left"}"""));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(request.Operation, Is.EqualTo(SymbolicOperation.LIMIT));
            Assert.That(request.Variable, Is.Null, "In strict mode, a model passes null for an argument it leaves out.");
            Assert.That(request.Approach, Is.EqualTo("0"));
            Assert.That(request.Direction, Is.EqualTo(ApproachFrom.Left));
            Assert.That(request.Order, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task ExecutesThroughTheComputationService()
    {
        var tool = new ComputeSymbolicallyTool(SERVICE, NullLogger<ComputeSymbolicallyTool>.Instance);
        var result = await tool.ExecuteAsync(Arguments("""{"operation": "factor", "expression": "x^2 - 5*x + 6"}"""), null!);
        Assert.That(result.JsonContent!["result"]!.GetValue<string>(), Is.EqualTo("(x - 3) * (x - 2)"));
    }
}