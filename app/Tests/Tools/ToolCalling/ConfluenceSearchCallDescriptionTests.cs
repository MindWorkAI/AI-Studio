using AIStudio.Provider;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the confirmation of a search of the Confluence wiki says the search is about to do.
/// </summary>
/// <remarks>
/// The trace masks the query, since it can be internal itself. The confirmation shows it all the same: nobody can
/// decide on a search without knowing what it looks for, and the request of a confirmation is never stored.
/// </remarks>
[TestFixture]
public sealed class ConfluenceSearchCallDescriptionTests
{
    private static readonly Dictionary<string, string> SETTINGS = new(StringComparer.Ordinal)
    {
        ["baseUrl"] = "https://wiki.example.org/confluence/",
    };

    private readonly IToolImplementation tool = new ConfluenceSearchTool(null!, null!, null!, null!);

    [Test]
    public async Task ASearchNamesTheWikiAndShowsTheQueryWhichTheTraceMasks()
    {
        var description = await this.tool.DescribeCallAsync(Arguments("""{"query":"  parental leave  "}"""), Context(SETTINGS));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Show(description), Is.EqualTo("The AI wants to search the Confluence wiki '[wiki.example.org]' for '[parental leave]'."));
            Assert.That(this.tool.SensitiveTraceArgumentNames, Does.Contain("query"), "The trace keeps masking the query.");
        }
    }

    [Test]
    public async Task ASearchInOneSpaceNamesIt()
    {
        var description = await this.tool.DescribeCallAsync(Arguments("""{"query":"parental leave","spaceKey":"HR"}"""), Context(SETTINGS));

        Assert.That(Show(description), Does.EndWith("The search covers only the space '[HR]'."));
    }

    [TestCase("""{"query":"parental leave","spaceKey":null}""")]
    [TestCase("""{"query":"parental leave","spaceKey":"  "}""")]
    public async Task ASearchOfTheWholeWikiNamesNoSpace(string argumentsJson)
    {
        var description = await this.tool.DescribeCallAsync(Arguments(argumentsJson), Context(SETTINGS));

        Assert.That(Show(description), Does.Not.Contain("space"));
    }

    [Test]
    public async Task NobodyIsAskedAboutASearchWhichCannotRun()
    {
        const string QUERY = """{"query":"parental leave"}""";

        var withoutAWiki = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.tool, QUERY, Context());
        var belowTheLevel = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.tool, QUERY, Context(SETTINGS, confidence: ConfidenceLevel.MEDIUM));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutAWiki, Is.EqualTo("The Confluence base URL is not configured correctly."));
            Assert.That(belowTheLevel, Is.EqualTo("Searching your company's wiki requires a High-confidence provider."));
        }
    }

    [TestCase("""{"query":""}""", TestName = "An empty query is refused")]
    [TestCase("""{"query":"parental\nleave"}""", TestName = "A query with a line break is refused")]
    [TestCase("""{"query":"parental leave","spaceKey":42}""", TestName = "A space key which is no text is refused")]
    public void ArgumentsWhichTheSearchRefusesAreRefusedHereAsWell(string argumentsJson) =>
        Assert.That(async () => await this.tool.DescribeCallAsync(Arguments(argumentsJson), Context(SETTINGS)), Throws.ArgumentException);
}