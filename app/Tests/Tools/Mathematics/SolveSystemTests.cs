using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mathematics;

/// <summary>
/// Checks solve_system of compute_symbolically from the arguments of a model to the result it reads.
/// </summary>
[TestFixture]
public sealed class SolveSystemTests
{
    private static readonly MathComputationService SERVICE = new(NullLogger<MathComputationService>.Instance);

    private static JsonElement Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static string RequestFor(string equations, params string[] variables) => $$"""{"operation": "solve_system", "expression": "{{equations}}", "variables": [{{string.Join(", ", variables.Select(variable => $"\"{variable}\""))}}]}""";

    private static Task<JsonObject> Solve(string equations, params string[] variables) => SERVICE.ComputeAsync(token => ComputeSymbolicallyTool.Compute(ComputeSymbolicallyTool.ReadRequest(Arguments(RequestFor(equations, variables))), NullLogger.Instance, token));

    private static Task<JsonObject> SolveWithMatrix(string json) => SERVICE.ComputeAsync(token => new LinearAlgebraComputation(LinearAlgebraArguments.Read(Arguments(json)), NullLogger.Instance, token).Compute().ToJson([]));

    private static string RequestRefusal(string json) => Assert.Throws<ArgumentException>(() => ComputeSymbolicallyTool.ReadRequest(Arguments(json)))!.Message;

    private static async Task<string> Refusal(string equations, params string[] variables) => (await Assert.ThrowsAsync<MathComputationException>(() => Solve(equations, variables)))!.Message;

    private static string Text(JsonNode json, string property) => json[property]!.GetValue<string>();

    private static bool IsComplete(JsonObject json) => json["complete"]!.GetValue<bool>();

    private static IEnumerable<string> Texts(JsonObject json, string property) => json[property]?.AsArray().Select(value => value!.GetValue<string>()) ?? [];

    /// <summary>
    /// The solutions in short, e.g., x = 3, y = 4.
    /// </summary>
    private static IEnumerable<string> Solutions(JsonObject json) => json["solutions"]?.AsArray().Select(solution => string.Join(", ", solution!["values"]!.AsObject().Select(value => $"{value.Key} = {Text(value.Value!, "value")}"))) ?? [];

    [Test]
    public async Task SolvesALinearSystem()
    {
        var result = await Solve("x + y = 3 and x - y = 1/2", "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Select(property => property.Key), Is.EqualTo(new[] { "operation", "expression", "latex", "variables", "solutions", "complete", "verification" }));
            Assert.That(Text(result, "operation"), Is.EqualTo("solve_system"));
            Assert.That(Text(result, "expression"), Is.EqualTo("x + y = 3 and x - y = 1 / 2"));
            Assert.That(Texts(result, "variables"), Is.EqualTo(new[] { "x", "y" }));
            Assert.That(Solutions(result), Is.EqualTo(new[] { "x = 7/4, y = 5/4" }));
            Assert.That(Text(result["solutions"]![0]!["values"]!["x"]!, "decimal"), Is.EqualTo("1.75"));
            Assert.That(result["solutions"]![0]!["values"]!["x"]!["real"]!.GetValue<bool>(), Is.True);
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
        }
    }

    [TestCase("(x + y = 3) and (x - y = 1)", "x = 2, y = 1")]
    [TestCase("x/3 + y/2 = 1 and 2*(x - y) = 1", "x = 3/2, y = 1")]
    [TestCase("(x + 1)^2 - x^2 = y and x + y = 4", "x = 1, y = 3")]
    [TestCase("sqrt(2)*x + y = 3 and x = sqrt(2)", "x = sqrt(2), y = 1")]
    [TestCase("x + i*y = 1 and x - i*y = 3", "x = 2, y = i")]
    [TestCase("x = y and y = 2 and x + y = 4", "x = 2, y = 2")]
    public async Task ReadsEquationsInAnyForm(string equations, string expected)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { expected }));
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved").Or.EqualTo("passed"));
        }
    }

    [Test]
    public async Task NamesTheFreeParameters()
    {
        var result = await Solve("x + y + z = 6 and x - y = 2", "x", "y", "z");
        var used = await Solve("p_1 + p_2 = 3", "p_1", "p_2");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { "x = (8 - p_1) / 2, y = (4 - p_1) / 2, z = p_1" }));
            Assert.That(Texts(result, "free_parameters"), Is.EqualTo(new[] { "p_1" }));
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            Assert.That(Texts(used, "free_parameters"), Is.EqualTo(new[] { "q_1" }), "p_1 is an unknown.");
        }
    }

    [Test]
    public async Task ProvesThatThereIsNoSolution()
    {
        var result = await Solve("x + y = 1 and 2*x + 2*y = 3", "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result["solutions"]!.AsArray(), Is.Empty);
            Assert.That(IsComplete(result), Is.True);
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            Assert.That(Texts(result, "issues"), Is.EqualTo(new[] { "The system has no solution." }));
        }
    }

    [Test]
    public async Task StatesTheConditionOnGivenVariables()
    {
        var result = await Solve("a*x + y = 1 and x + a*y = 1", "x", "y");
        var divided = await Solve("b*x/b = 1 and y = 2", "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Solutions(result), Is.EqualTo(new[] { "x = 1 / (a + 1), y = 1 / (a + 1)" }));
            Assert.That(Text(result, "condition"), Is.EqualTo("not (a + 1) * (a - 1) = 0"));
            Assert.That(Text(result, "verification"), Is.EqualTo("proved"));
            Assert.That(Texts(result, "issues"), Is.EqualTo(new[] { "For values which violate the condition, the system can have no solution, or further ones.", "These variables count as given, since argument 'variables' does not name them: a." }));
            Assert.That(Solutions(divided), Is.EqualTo(new[] { "x = 1, y = 2" }));
            Assert.That(Text(divided, "condition"), Is.EqualTo("not b = 0"), "For b = 0, the first equation has no value, although b cancels.");
        }
    }

    [TestCase("2*x + 3*y = 5 and x - y = 1", """{"operation": "solve_linear_system", "matrix": [["2", "3"], ["1", "-1"]], "vectors": [["5", "1"]]}""")]
    [TestCase("x + 2*y = 3 and 2*x + 4*y = 6", """{"operation": "solve_linear_system", "matrix": [["1", "2"], ["2", "4"]], "vectors": [["3", "6"]]}""")]
    [TestCase("a*x + b*y = 1 and b*x + a*y = 0", """{"operation": "solve_linear_system", "matrix": [["a", "b"], ["b", "a"]], "vectors": [["1", "0"]]}""")]
    [TestCase("sqrt(2)*x + pi*y = 1 and x + y = 0", """{"operation": "solve_linear_system", "matrix": [["sqrt(2)", "pi"], ["1", "1"]], "vectors": [["1", "0"]]}""")]
    public async Task GivesTheSameAnswerAsLinearAlgebra(string equations, string request)
    {
        var system = await Solve(equations, "x", "y");
        var matrix = await SolveWithMatrix(request);
        using (Assert.EnterMultipleScope())
        {
            Assert.That($"[{string.Join(", ", system["solutions"]![0]!["values"]!.AsObject().Select(value => Text(value.Value!, "value")))}]", Is.EqualTo(Text(matrix, "result")));
            Assert.That(system["condition"]?.GetValue<string>(), Is.EqualTo(matrix["condition"]?.GetValue<string>()));
            Assert.That(Texts(system, "free_parameters"), Is.EqualTo(Texts(matrix, "free_parameters")));
            Assert.That(Text(system, "verification"), Is.EqualTo(Text(matrix, "verification")));
        }
    }

    [TestCase("e^x = y and x + y = 1")]
    [TestCase("ln(x) - ln(x) + x = 0 and x = y")]
    public async Task SaysWhenNothingIsDecided(string equations)
    {
        var result = await Solve(equations, "x", "y");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ContainsKey("solutions"), Is.False, "An empty list would say that there is none.");
            Assert.That(IsComplete(result), Is.False);
            Assert.That(Text(result, "verification"), Is.EqualTo("not_possible"));
            Assert.That(Texts(result, "issues"), Is.EqualTo(new[] { "The tool found neither a solution of this system nor a proof that it has none." }));
        }
    }

    [Test]
    public void ChecksTheArguments()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RequestRefusal("""{"operation": "solve_system", "expression": "x = 1"}"""), Is.EqualTo("Argument 'variables' is required for the operation 'solve_system': it names the unknowns, such as [\"x\", \"y\"]."));
            Assert.That(RequestRefusal("""{"operation": "solve_system", "expression": "x = 1", "variables": []}"""), Does.StartWith("Argument 'variables' is required"));
            Assert.That(RequestRefusal("""{"operation": "solve_system", "expression": "x = 1", "variables": "x, y"}"""), Does.StartWith("Argument 'variables' must be a list of variables, such as [\"x\", \"y\"], but was "));
            Assert.That(RequestRefusal("""{"operation": "solve_system", "expression": "x = 1", "variables": ["x", 1]}"""), Is.EqualTo("Argument 'variables' must be a list of variables, such as [\"x\", \"y\"], but one of its entries was 1."));
            Assert.That(RequestRefusal("""{"operation": "solve_system", "expression": "x = 1", "variables": ["x"], "variable": "x"}"""), Is.EqualTo("Argument 'variable' is not used by the operation 'solve_system'. Leave it out."));
            Assert.That(RequestRefusal("""{"operation": "solve", "expression": "x = 1", "variables": ["x"]}"""), Is.EqualTo("Argument 'variables' is not used by the operation 'solve'. Leave it out."));
            Assert.That(() => ComputeSymbolicallyTool.ReadRequest(Arguments("""{"operation": "solve", "expression": "x = 1", "variables": []}""")), Throws.Nothing, "Some models pass a list for every argument.");
        }
    }

    [Test]
    public async Task RefusesWhatIsNoSystemOfEquations()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Refusal("x + y = 3, x - y = 1", "x", "y"), Is.EqualTo("Argument 'expression' has more than one equals sign, but no 'and' outside of parentheses. The equations of a system are joined by 'and', such as x + y = 3 and x - y = 1."));
            Assert.That(await Refusal("x + y = 3 and x > 1", "x", "y"), Is.EqualTo("Argument 'expression, equation 2' is 'x > 1', which is no equation. A system holds only equations, joined by 'and', such as x + y = 3 and x - y = 1."));
            Assert.That(await Refusal("x + y = 3 and x - y", "x", "y"), Does.StartWith("Argument 'expression, equation 2' is 'x - y', which is no equation."));
            Assert.That(await Refusal("x + y = 3 or x = 1 and y = 2", "x", "y"), Does.StartWith("Argument 'expression, equation 1' contains 2 equals signs"));
            Assert.That(await Refusal("x + y = 3 and", "x", "y"), Is.EqualTo("Argument 'expression, equation 2' is empty."));
            Assert.That(await Refusal("x + y = 3 and 2x = 1", "x", "y"), Does.StartWith("Argument 'expression, equation 2' has no operator between '2' and 'x'"));
            Assert.That(await Refusal("x + y = 3 and x = {1, 2}", "x", "y"), Does.Contain("the sides of an equation are single numbers or formulas for them."));
            Assert.That(await Refusal("x + y = 3 and x = integral(t, t, 0, 1)", "x", "y"), Does.Contain("is no part of a system of equations, only its result is."));
            Assert.That(await Refusal("x + y = 3 and x = y/0", "x", "y"), Does.Contain("Argument 'expression, equation 2'").Or.Contain("divides by 0"));
            Assert.That(await Refusal(string.Join(" and ", Enumerable.Repeat("x = 1", 21)), "x"), Is.EqualTo("The system has 21 equations and 1 unknowns, but at most 20 of each are read."));
        }
    }

    [Test]
    public async Task RefusesUnknownsWhichDoNotGoWithTheEquations()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Refusal("x + y = 3", "x", "z"), Is.EqualTo("Argument 'variables' names 'z', which occurs in no equation of argument 'expression'."));
            Assert.That(await Refusal("x + y = 3", "x", "x"), Is.EqualTo("Argument 'variables' names 'x' more than once."));
            Assert.That(await Refusal("x + pi = 3", "x", "pi"), Is.EqualTo("Argument 'variables' must name the unknowns, such as [\"x\", \"y\"], but has 'pi'."));
            Assert.That(await Refusal("x + y = 3", "x + y"), Does.StartWith("Argument 'variables' must name the unknowns"));
            Assert.That(await Refusal("x + y = 3", "x", ""), Is.EqualTo("Argument 'variables' is empty."));
        }
    }

    [Test]
    public async Task CountsRootsAndVariablesAsMatricesDo()
    {
        string[] unknowns = [..Enumerable.Range(1, 11).Select(number => $"x_{number}")];
        var numbers = await Solve(string.Join(" and ", unknowns.Select((unknown, index) => $"{unknown} + x_1 = {index}")), unknowns);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(IsComplete(numbers), Is.True);
            Assert.That(await Refusal(string.Join(" and ", unknowns.Select(unknown => $"{unknown} + x_1 = sqrt(2)")), unknowns), Is.EqualTo("The system has 11 equations and 11 unknowns, but the tool computes exactly with at most 10 equations and unknowns when a coefficient has a root, i, or a value such as pi."));
            Assert.That(await Refusal(string.Join(" and ", unknowns.Select(unknown => $"{unknown} + a*x_1 = 1")), unknowns), Does.EndWith("at most 10 equations and unknowns when a coefficient has variables."));
        }
    }
}