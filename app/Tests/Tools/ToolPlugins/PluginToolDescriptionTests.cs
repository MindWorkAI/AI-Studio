using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolPlugins;

/// <summary>
/// Checks what the user reads about a call of a tool plugin before they confirm it.
/// </summary>
/// <remarks>
/// The descriptions come from the executor, as for a real confirmation, so what it makes of refused
/// arguments is part of the test. The settings are reached through Program.SERVICE_PROVIDER, which is
/// why this fixture does not run alongside others.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class PluginToolDescriptionTests : PluginToolTestBase
{
    [Test]
    public async Task TheSentencesCarryTheArguments()
    {
        var description = await this.DescribeAsync("""{ "term": "Straße ẞ 日本", "language": "German" }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(description), Is.EqualTo("The AI wants to look up '[Straße ẞ 日本]'. It searches in the language '[German]'."));
            Assert.That(description.Details, Is.Empty);
        }
    }

    [TestCase("""{ "term": "Budget" }""", TestName = "An optional argument which is missing")]
    [TestCase("""{ "term": "Budget", "language": null }""", TestName = "An optional argument which is null")]
    public async Task ASentenceWithoutItsArgumentIsLeftOut(string argumentsJson)
    {
        var description = await this.DescribeAsync(argumentsJson);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(description), Is.EqualTo("The AI wants to look up '[Budget]'."));
            Assert.That(description.Details, Is.Empty);
        }
    }

    [Test]
    public async Task AnArgumentWithoutASentenceIsListed()
    {
        var description = await this.DescribeAsync("""{ "term": "Budget", "description": "The plan for 2027" }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(description), Is.EqualTo("The AI wants to look up '[Budget]'."));
            Assert.That(description.Details, Is.EqualTo(new Dictionary<string, string> { ["description"] = "The plan for 2027" }));
        }
    }

    [Test]
    public async Task AnArgumentWhoseSentenceIsLeftOutIsListedAsWell()
    {
        var description = await this.DescribeAsync("""{ "term": "Budget", "description": "The plan for 2027" }""", """
            TOOLS.look_up.Confirmation = { "The AI wants to look up '{term}'.", "It looks for '{description}' in the language '{language}'." }
            """);

        Assert.That(description.Details, Is.EqualTo(new Dictionary<string, string> { ["description"] = "The plan for 2027" }), "Otherwise the user would not learn that the call passes it on.");
    }

    [Test]
    public async Task EveryKindOfValueIsShownAsItIs()
    {
        var description = await this.DescribeAsync("""{ "year": 2026, "share": 0.25, "names": ["Köln", "Łódź"], "isExact": true, "filter": { "city":  "Köln" }, "none": [] }""", """
            TOOLS.look_up.Parameters = { type = "object", required = { "year", "share", "names", "isExact", "filter", "none" }, properties = {
                year = { type = "integer" },
                share = { type = "number" },
                names = { type = "array", items = { type = "string" } },
                isExact = { type = "boolean" },
                filter = { type = "object", properties = { city = { type = "string" } } },
                none = { type = "array", items = { type = "string" } },
            } }
            TOOLS.look_up.Confirmation = "Year {year}, share {share}, names {names}, exact {isExact}, filter {filter}, none {none}."
            """);

        var values = description.Sentences.Single().Values;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(values[0].Items, Is.EqualTo(new[] { "2026" }), "The thousands are not separated, since the number may be a year.");
            Assert.That(values[1].Items, Is.EqualTo(new[] { 0.25.ToString(I18N.I.Culture) }));
            Assert.That(values[2].Items, Is.EqualTo(new[] { "Köln", "Łódź" }), "Each entry stands on its own, so a comma inside one cannot pass for two.");
            Assert.That(values[3].Items, Is.EqualTo(new[] { "true" }));
            Assert.That(values[4].Items, Is.EqualTo(new[] { """{"city":"Köln"}""" }));
            Assert.That(values[5].Items, Is.EqualTo(new[] { "[]" }), "A value is never without any text.");
        }
    }

    [Test]
    public async Task AListWithoutASentenceIsListedWithCommas()
    {
        var description = await this.DescribeAsync("""{ "term": "Budget", "names": ["Köln", "Łódź", "日本"] }""", """
            TOOLS.look_up.Parameters = { type = "object", required = { "term" }, properties = {
                term = { type = "string" },
                names = { type = "array", items = { type = "string" } },
            } }
            TOOLS.look_up.Confirmation = "The AI wants to look up '{term}'."
            """);

        Assert.That(description.Details, Is.EqualTo(new Dictionary<string, string> { ["names"] = "Köln, Łódź, 日本" }));
    }

    [Test]
    public async Task RefusedArgumentsAreListedAsTheModelSentThem()
    {
        var description = await this.DescribeAsync("""{ "term": "Budget", "language": "Klingon" }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(description.Sentences.Select(sentence => sentence.Template), Has.None.Contain("look up"), "The tool refuses the call, so the sentences would promise something which does not happen.");
            Assert.That(description.Details, Is.EqualTo(new Dictionary<string, string> { ["term"] = "Budget", ["language"] = "Klingon" }));
        }
    }

    [Test]
    public async Task NoCodeOfThePluginRunsBeforeTheConfirmation()
    {
        var description = await this.DescribeAsync("""{ "term": "Budget" }""", """TOOLS.look_up.Execute = function(args, ctx) error("Lua ran.") end""");

        Assert.That(Show(description), Is.EqualTo("The AI wants to look up '[Budget]'."));
    }

    [Test]
    public async Task TheUserReadsTheFilteredSentences()
    {
        var description = await this.DescribeAsync("""{ "term": "Budget" }""", $$"""TOOLS.look_up.Confirmation = "The AI wants to look up '{term}'. {{PASSAGE}}" """);

        Assert.That(Show(description), Is.EqualTo($"The AI wants to look up '[Budget]'. {FakeRuntime.REDACTION_MARKER}"));
    }

    /// <summary>
    /// Describes a call of the tool look_up for its confirmation.
    /// </summary>
    /// <param name="argumentsJson">The arguments the model passed.</param>
    /// <param name="changes">Lua code which changes the plugin.</param>
    private async Task<ToolCallDescription> DescribeAsync(string argumentsJson, string changes = "")
    {
        using var plugin = await ToolPluginSample.LoadAsync(changes: changes);
        var registry = await this.CreateRegistryWithAsync(plugin);
        var definition = registry.GetDefinition(LOOK_UP_TOOL_ID)!;
        return await this.CreateToolExecutor(registry: registry).DescribeCallAsync(definition, registry.GetImplementation(definition.ImplementationKey)!, argumentsJson, new ChatThread(), new NoProvider(), CancellationToken.None);
    }

    /// <summary>
    /// The sentences as the confirmation shows them, with each value in square brackets.
    /// </summary>
    private static string Show(ToolCallDescription description) => string.Concat(ToolCallSentenceTemplate.Render(description.Sentences).Select(part => part.IsValue ? $"[{part.Text}]" : part.Text));
}