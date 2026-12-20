using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the confirmation of a web search says the search is about to do.
/// </summary>
/// <remarks>
/// The model often leaves the language and the number of results out, and the settings decide them. The confirmation
/// names what the search will actually use, so that the user never allows something else than what runs.
/// </remarks>
[TestFixture]
public sealed class WebSearchToolCallDescriptionTests
{
    private static readonly Dictionary<string, string> SETTINGS = new(StringComparer.Ordinal)
    {
        ["defaultLanguage"] = "de-DE",
        ["maxResults"] = "10",
    };

    private readonly IToolImplementation tool = new WebSearchTool([], null!, null!, NullLogger<WebSearchTool>.Instance);

    [Test]
    public async Task ASearchNamesItsQueryLanguagePeriodAndPages()
    {
        var description = await this.tool.DescribeCallAsync(Arguments("""{"query":"news today","time_range":"day"}"""), Context(SETTINGS));

        Assert.That(Show(description), Is.EqualTo("The AI wants to run a web search with the query '[news today]'. The search looks for results in the language '[German (Germany)]'. The results should come from the last 24 hours. The AI wants to read the content of at most [10] of the pages found."));
    }

    [Test]
    public async Task TheLanguageOfTheModelComesBeforeTheConfiguredOne()
    {
        var description = await this.tool.DescribeCallAsync(Arguments("""{"query":"actualités","language":"fr-FR"}"""), Context(SETTINGS));

        Assert.That(Show(description), Does.Contain("in the language '[French (France)]'"));
    }

    [Test]
    public async Task ALanguageWhichTheSettingsDoNotOfferShowsAsTheModelWroteIt()
    {
        var description = await this.tool.DescribeCallAsync(Arguments("""{"query":"news","language":"pt-BR"}"""), Context(SETTINGS));

        Assert.That(Show(description), Does.Contain("in the language '[pt-BR]'"));
    }

    [Test]
    public async Task ASearchInAllLanguagesSaysSo()
    {
        var description = await this.tool.DescribeCallAsync(Arguments("""{"query":"news","language":"all"}"""), Context(SETTINGS));

        Assert.That(Show(description), Does.Contain("The search looks for results in all languages."));
    }

    [TestCase("week", "The results should come from the last 7 days.")]
    [TestCase("month", "The results should come from the last 30 days.")]
    [TestCase("year", "The results should come from the last 12 months.")]
    public async Task APeriodIsCountedBackFromNow(string timeRange, string expected)
    {
        var description = await this.tool.DescribeCallAsync(Arguments($$"""{"query":"news","time_range":"{{timeRange}}"}"""), Context(SETTINGS));

        Assert.That(Show(description), Does.Contain(expected));
    }

    [Test]
    public async Task ASearchWithoutAPeriodSaysNothingAboutOne()
    {
        var description = await this.tool.DescribeCallAsync(Arguments("""{"query":"news"}"""), Context(SETTINGS));

        Assert.That(Show(description), Does.Not.Contain("should come from"));
    }

    [TestCase("""{"query":"news","limit":50}""", "at most [20] of the pages found", TestName = "The limit of the tool caps the number of pages")]
    [TestCase("""{"query":"news","limit":3}""", "at most [3] of the pages found", TestName = "The number of pages of the model comes before the configured one")]
    [TestCase("""{"query":"news","limit":1}""", "The AI wants to read the content of only the first page found.", TestName = "A single page is named as such")]
    public async Task TheNumberOfPagesIsTheOneTheSearchUses(string argumentsJson, string expected)
    {
        var description = await this.tool.DescribeCallAsync(Arguments(argumentsJson), Context(SETTINGS));

        Assert.That(Show(description), Does.Contain(expected));
    }

    [Test]
    public async Task WithoutSettingsTheDefaultNumberOfPagesCounts()
    {
        var description = await this.tool.DescribeCallAsync(Arguments("""{"query":"news"}"""), Context());

        Assert.That(Show(description), Is.EqualTo("The AI wants to run a web search with the query '[news]'. The AI wants to read the content of at most [5] of the pages found."));
    }

    [TestCase("""{"query":"news","page":1}""", false)]
    [TestCase("""{"query":"news","page":3}""", true)]
    public async Task OnlyAFurtherPageOfResultsIsNamed(string argumentsJson, bool named)
    {
        var description = await this.tool.DescribeCallAsync(Arguments(argumentsJson), Context(SETTINGS));

        Assert.That(Show(description).Contains("The AI asks for page [3] of the search results."), Is.EqualTo(named));
    }

    [Test]
    public void ArgumentsWhichTheSearchRefusesAreRefusedHereAsWell() =>
        Assert.That(async () => await this.tool.DescribeCallAsync(Arguments("""{"query":"news","time_range":"decade"}"""), Context(SETTINGS)), Throws.ArgumentException);
}