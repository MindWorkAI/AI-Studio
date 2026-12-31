using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Checks that Read Web Page leaves the papers to Read Paper, which keeps them and asks their databases sparingly.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class PapersAsWebPagesTests : ToolRegistryTestBase
{
    // The model chooses the addresses here, which only the free address choice allows:
    private static readonly Dictionary<string, string> ANY_ADDRESS = new(StringComparer.Ordinal)
    {
        ["freeAddressChoice"] = nameof(FreeAddressChoice.ON),
    };

    private static readonly ToolDefinition READ_PAPER = new()
    {
        Id = ToolSelectionRules.READ_PAPER_TOOL_ID,
        SettingsOwnerId = ScholarlyDatabases.OWNER_ID,
        SettingsSchema = Databases().AddSettings(ToolSettingsSchemaBuilder.Create()).Build(),
    };

    [TestCase("https://paperbase.example.org/abs/42v2")]
    [TestCase("https://paperbase.example.org/abs/42")]
    [TestCase("https://paperbase.example.org/pdf/42v2")]
    public async Task APaperIsLeftToTheToolWhichReadsPapers(string address)
    {
        var refusal = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.CreateTool(), $$"""{"url":"{{address}}"}""", Context(ANY_ADDRESS, offeredToolDefinitions: [READ_PAPER]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refusal, Does.Contain("PaperBase").And.Contain("read_paper"), "The model learns which tool to call instead.");
            Assert.That(refusal, Does.Not.Contain("42"), "A refusal repeats no address.");
        }
    }

    [Test]
    public async Task OtherPagesOfTheDatabaseAreReadAsUsual() => Assert.That(await this.IsReadAsync("https://paperbase.example.org/list/recent", [READ_PAPER]), Is.True);

    [Test]
    public async Task WithoutTheToolForPapersAPaperIsAPageLikeAnyOther() => Assert.That(await this.IsReadAsync("https://paperbase.example.org/abs/42v2", []), Is.True);

    [Test]
    public async Task APaperOfADatabaseWhichIsSwitchedOffIsAPageLikeAnyOther()
    {
        this.SettingsManager.ConfigurationData.Tools.Settings[ScholarlyDatabases.OWNER_ID] = new() { ["paperbase.enabled"] = nameof(ScholarlyDatabaseUse.OFF) };

        Assert.That(await this.IsReadAsync("https://paperbase.example.org/abs/42v2", [READ_PAPER]), Is.True, "Read Paper would refuse it, so nobody could read it at all.");
    }

    private async Task<bool> IsReadAsync(string address, IReadOnlyList<ToolDefinition> offeredToolDefinitions) =>
        await this.CreateTool().DescribeCallAsync(Arguments($$"""{"url":"{{address}}"}"""), Context(ANY_ADDRESS, offeredToolDefinitions: offeredToolDefinitions)) is { } description && Show(description).Contains(address, StringComparison.Ordinal);

    private IToolImplementation CreateTool() => new ReadWebPageTool(null!, null!, this.CreateToolSettingsService(), NullLogger<ReadWebPageTool>.Instance, scholarlyDatabases: Databases());

    private static ScholarlyDatabases Databases() => new([new FakePaperProvider(string.Empty)]);
}