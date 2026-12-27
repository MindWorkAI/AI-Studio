using System.Text.Json;

using AIStudio.Models;
using AIStudio.Provider.Anthropic;

namespace AIStudio.Tests.Provider.ToolCalling;

/// <summary>
/// Checks which tools of a request to Anthropic stay in strict mode.
/// </summary>
/// <remarks>
/// Anthropic refuses the whole request when its strict tools together exceed one of three limits, so
/// a person who selected many tools got no answer at all. A tool beyond the limits goes out without
/// strict mode instead.
/// </remarks>
[TestFixture]
public sealed class AnthropicStrictToolBudgetTests
{
    /// <summary>
    /// The limits of Claude up to version 5.5.
    /// </summary>
    private static readonly StrictToolLimits TIGHT = new(20, 24, 16);

    /// <summary>
    /// The limits of Claude after version 5.5.
    /// </summary>
    private static readonly StrictToolLimits WIDE = new(256, null, null);

    [Test]
    public void ToolsWhichUseTheWholeBudgetStayStrict()
    {
        var offered = AnthropicStrictToolBudget.Apply([WithOptionals("a", 20), WithOptionals("b", 4), WithOptionals("c", 0)], TIGHT);

        Assert.That(StrictNames(offered), Is.EqualTo(new[] { "a", "b", "c" }), "24 optional parameters are allowed.");
    }

    [Test]
    public void OneOptionalParameterTooManyCostsOneToolItsStrictMode()
    {
        var offered = AnthropicStrictToolBudget.Apply([WithOptionals("a", 20), WithOptionals("b", 5), WithOptionals("c", 4)], TIGHT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offered.Select(tool => tool.Name), Is.EqualTo(new[] { "a", "b", "c" }), "No tool stays away, and the order is kept.");
            Assert.That(StrictNames(offered), Is.EqualTo(new[] { "a", "c" }), "The smaller tool behind the one which does not fit still does.");
        }
    }

    [Test]
    public void TheTwentyFirstToolGoesOutWithoutStrictMode()
    {
        var tools = Enumerable.Range(1, 21).Select(number => WithOptionals($"tool_{number}", 0)).ToList();
        var offered = AnthropicStrictToolBudget.Apply(tools, TIGHT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offered, Has.Count.EqualTo(21));
            Assert.That(StrictNames(offered), Is.EqualTo(tools.Take(20).Select(tool => tool.Name)));
        }
    }

    [Test]
    public void OneUnionParameterTooManyCostsOneToolItsStrictMode()
    {
        const string TYPE_LIST = """{"type":["string","null"]}""";
        const string ANY_OF = """{"anyOf":[{"type":"string"},{"type":"integer"}]}""";
        var offered = AnthropicStrictToolBudget.Apply([WithRequired("a", 10, TYPE_LIST), WithRequired("b", 6, ANY_OF), WithRequired("c", 1, TYPE_LIST)], TIGHT);

        Assert.That(StrictNames(offered), Is.EqualTo(new[] { "a", "b" }), "16 parameters with a union type are allowed, whichever way they are written.");
    }

    [Test]
    public void AToolWhichIsNotStrictUsesNothing()
    {
        var notStrict = WithOptionals("a", 24) with { Strict = false };
        var offered = AnthropicStrictToolBudget.Apply([notStrict, WithOptionals("b", 24)], TIGHT);

        Assert.That(StrictNames(offered), Is.EqualTo(new[] { "b" }));
    }

    [Test]
    public void OptionalParametersInsideAListOfObjectsCount()
    {
        const string ROWS = """{"type":"array","items":{"type":"object","properties":{"name":{"type":"string"},"unit":{"type":"string"},"note":{"type":"string"}},"required":["name"],"additionalProperties":false}}""";
        var usage = StrictToolUsage.Of(WithRequired("a", 1, ROWS).InputSchema);

        Assert.That(usage, Is.EqualTo(new StrictToolUsage(1, 2, 0)), "The list itself is required, but two parameters of its entries are not.");
    }

    [Test]
    public void AModelWithoutALimitOnOptionalParametersKeepsAllToolsStrict()
    {
        var offered = AnthropicStrictToolBudget.Apply([WithOptionals("a", 20), WithOptionals("b", 20)], WIDE);

        Assert.That(StrictNames(offered), Is.EqualTo(new[] { "a", "b" }));
    }

    [Test]
    public void AModelNobodyStatedLimitsForKeepsAllToolsStrict()
    {
        var tools = Enumerable.Range(1, 30).Select(number => WithOptionals($"tool_{number}", 2)).ToList();
        var offered = AnthropicStrictToolBudget.Apply(tools, StrictToolLimits.UNKNOWN);

        Assert.That(StrictNames(offered), Has.Count.EqualTo(30));
    }

    [Test]
    public void OnlyStrictModeChangesForAToolBeyondTheLimits()
    {
        var tool = WithOptionals("a", 25);
        var offered = AnthropicStrictToolBudget.Apply([tool], TIGHT).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offered.Strict, Is.False);
            Assert.That(offered.Description, Is.EqualTo(tool.Description));
            Assert.That(offered.InputSchema.GetRawText(), Is.EqualTo(tool.InputSchema.GetRawText()));
        }
    }

    [Test]
    public void AnotherToolAtTheEndChangesNothingForTheToolsBeforeIt()
    {
        //
        // Prompt caching compares the request from its start. A tool which changed because of one
        // behind it would throw away what the provider kept of everything between the two.
        //
        AnthropicTool[] tools = [WithOptionals("a", 14), WithOptionals("b", 13), WithOptionals("c", 6)];
        var before = AnthropicStrictToolBudget.Apply(tools, TIGHT);
        var after = AnthropicStrictToolBudget.Apply([..tools, WithOptionals("d", 4)], TIGHT);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(StrictNames(before), Is.EqualTo(new[] { "a", "c" }));
            Assert.That(StrictNames(after), Is.EqualTo(new[] { "a", "c", "d" }));
        }
    }

    private static List<string> StrictNames(IEnumerable<AnthropicTool> tools) => tools.Where(tool => tool.Strict).Select(tool => tool.Name).ToList();

    /// <summary>
    /// A strict tool with one required parameter and the given number of optional ones.
    /// </summary>
    private static AnthropicTool WithOptionals(string name, int optionalParameters)
    {
        var parameters = Enumerable.Range(1, optionalParameters).Select(number => $$""","optional_{{number}}":{"type":"string"}""");
        return Tool(name, $$"""{"type":"object","properties":{"query":{"type":"string"}{{string.Concat(parameters)}}},"required":["query"],"additionalProperties":false}""");
    }

    /// <summary>
    /// A strict tool with the given number of required parameters, all with the same schema.
    /// </summary>
    private static AnthropicTool WithRequired(string name, int requiredParameters, string parameterSchema)
    {
        var names = Enumerable.Range(1, requiredParameters).Select(number => $"required_{number}").ToList();
        var properties = string.Join(",", names.Select(parameterName => $"\"{parameterName}\":{parameterSchema}"));
        return Tool(name, $$"""{"type":"object","properties":{{{properties}}},"required":{{JsonSerializer.Serialize(names)}},"additionalProperties":false}""");
    }

    private static AnthropicTool Tool(string name, string inputSchema) => new()
    {
        Name = name,
        Description = $"What {name} does.",
        Strict = true,
        InputSchema = JsonSerializer.Deserialize<JsonElement>(inputSchema),
    };
}