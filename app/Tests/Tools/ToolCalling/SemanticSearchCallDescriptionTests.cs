using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.SemanticSearch;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the confirmation of Semantic Search says the search is about to do.
/// </summary>
/// <remarks>
/// The confirmation names the data sources by the names the user gave them, never by their IDs, which are all the
/// model knows of them.
/// </remarks>
[TestFixture]
public sealed class SemanticSearchCallDescriptionTests
{
    private static readonly IDataSource HANDBOOK = new DataSourceLocalDirectory { Num = 1, Id = "11111111-1111-1111-1111-111111111111", Name = "Handbook", MaxMatches = 10 };
    private static readonly IDataSource INTRANET = new DataSourceERI_V1 { Num = 2, Id = "33333333-3333-3333-3333-333333333333", Name = "Intranet ä ß € é ø ş ł ж 日本 한", MaxMatches = 10 };
    private static readonly IReadOnlyList<IDataSource> OFFERED = [HANDBOOK, INTRANET];

    [Test]
    public void ASearchOfSeveralDataSourcesNamesEachOfThem()
    {
        var description = Describe("""{"query":"travel expenses"}""", OFFERED);

        Assert.That(Show(description), Is.EqualTo("The AI wants to search the data sources [Handbook], [Intranet ä ß € é ø ş ł ж 日本 한] for '[travel expenses]'."));
    }

    [Test]
    public void ASearchOfOneDataSourceNamesIt()
    {
        var description = Describe($$"""{"query":"travel expenses","data_source_ids":["{{HANDBOOK.Id}}"]}""", OFFERED);

        Assert.That(Show(description), Is.EqualTo("The AI wants to search the data source '[Handbook]' for '[travel expenses]'."));
    }

    [Test]
    public void AFurtherPageIsNamed()
    {
        var description = Describe($$"""{"query":"travel expenses","data_source_ids":["{{HANDBOOK.Id}}"],"page":2}""", OFFERED);

        Assert.That(Show(description), Does.EndWith("The AI asks for page [2] of the results."));
    }

    [Test]
    public async Task NobodyIsAskedAboutASearchWithoutDataSourcesToSearch()
    {
        // A chat without data sources decides before any of them is checked, so the tool needs no other of its services:
        var context = Context();
        var tool = new SemanticSearchTool(context.SettingsManager, null!, null!, null!, NullLogger<SemanticSearchTool>.Instance);

        var refusal = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(tool, """{"query":"travel expenses"}""", context);

        Assert.That(refusal, Is.EqualTo("None of the data sources of this chat can be searched right now."));
    }

    [Test]
    public void ADataSourceNotOfferedIsRefusedHereAsWell() =>
        Assert.That(() => Describe("""{"query":"travel expenses","data_source_ids":["44444444-4444-4444-4444-444444444444"]}""", OFFERED), Throws.ArgumentException);

    private static ToolCallDescription Describe(string argumentsJson, IReadOnlyList<IDataSource> offered) => SemanticSearchTool.DescribeRequest(SemanticSearchTool.ReadRequest(Arguments(argumentsJson), offered));
}