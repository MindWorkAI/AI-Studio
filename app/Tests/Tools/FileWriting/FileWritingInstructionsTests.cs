using AIStudio.Provider;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Tables;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Checks what a request tells the model about the tools which write files, for each way of selecting them.
/// </summary>
/// <remarks>
/// Create Table is an entry of its own in the tool selection, next to the collection of the other tools. Both follow the
/// same rules, and each points at tools of the other, which the request may not offer.
/// </remarks>
[TestFixture]
[NonParallelizable]
public sealed class FileWritingInstructionsTests : ToolRegistryTestBase
{
    private const string CREATE_FILES = ToolSelectionRules.CREATE_FILES_COLLECTION_ID;
    private const string CREATE_TABLE = ToolSelectionRules.CREATE_TABLE_TOOL_ID;
    private const string MATHEMATICS = ToolSelectionRules.MATHEMATICS_COLLECTION_ID;

    private string writeFolder = string.Empty;
    private ToolRegistry registry = null!;

    [SetUp]
    public void CreateTools()
    {
        this.writeFolder = Directory.CreateTempSubdirectory("ai-studio-file-writing-").FullName;
        this.SettingsManager.ConfigurationData.Tools.Settings[FilesToolSettingsFields.OWNER_ID] = new(StringComparer.Ordinal)
        {
            [FileWritingSettings.WRITE_FOLDER_SETTING] = this.writeFolder,
        };

        var toolSettingsService = this.CreateToolSettingsService();
        var defaultWriteFolder = new DefaultWriteFolder(null, LinuxPackageType.NOT_APPLICABLE);
        var computationService = new MathComputationService(NullLogger<MathComputationService>.Instance);
        IToolImplementation[] tools =
        [
            new WriteFileTool(toolSettingsService, defaultWriteFolder, NullLogger<WriteFileTool>.Instance),
            new CreateDocumentTool(this.SettingsManager, toolSettingsService, defaultWriteFolder, null!, null!, null!, null!, NullLogger<CreateDocumentTool>.Instance),
            new CreateTableTool(this.SettingsManager, toolSettingsService, defaultWriteFolder, null!, null!, null!, NullLogger<CreateTableTool>.Instance),
            new CalculateTool(computationService),
            new ComputeSymbolicallyTool(computationService, NullLogger<ComputeSymbolicallyTool>.Instance),
            new LinearAlgebraTool(computationService, null!, null!, NullLogger<LinearAlgebraTool>.Instance),
            new LookUpFormulaTool(computationService),
            new SearchToolsTool(),
        ];

        this.registry = this.CreateRegistry([new CodeToolSource(tools, [new FileWritingToolCollection(), new MathematicsToolCollection()])]);
    }

    [TearDown]
    public void DeleteWriteFolder() => Directory.Delete(this.writeFolder, true);

    [TestCase(CREATE_FILES)]
    [TestCase(CREATE_TABLE)]
    [TestCase(CREATE_FILES, CREATE_TABLE)]
    public async Task ARequestHoldsTheRulesForAllOfThemOnce(params string[] selection)
    {
        var prompt = ToolSelectionRules.BuildToolPolicyPrompt(await this.OfferAsync(selection));

        Assert.That(prompt.Split("The user confirms every call before it runs.").Length - 1, Is.EqualTo(1), prompt);
    }

    [Test]
    public async Task CreateTableBringsTheMathematicsToolsAlong()
    {
        var offered = await this.OfferAsync(CREATE_TABLE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.registry.NormalizeSelection([CREATE_TABLE]), Is.EquivalentTo(new[] { CREATE_TABLE, MATHEMATICS }), "The user sees what runs.");
            Assert.That(offered.Select(definition => definition.Id), Is.EquivalentTo(new[] { CREATE_TABLE, ToolSelectionRules.CALCULATE_TOOL_ID, ToolSelectionRules.COMPUTE_SYMBOLICALLY_TOOL_ID, ToolSelectionRules.LINEAR_ALGEBRA_TOOL_ID, ToolSelectionRules.LOOK_UP_FORMULA_TOOL_ID }));
            Assert.That(ToolSelectionRules.BuildToolPolicyPrompt(offered), Does.Contain("Take every other number you work out, also one for the `inputs` or for your answer, from `calculate`"));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ATableIsWrittenWithoutTheMathematicsToolsAsWell(bool switchedOffByOrganization)
    {
        var switchedOff = switchedOffByOrganization ? this.SettingsManager.ConfigurationData.Tools.DisabledToolIds : this.SettingsManager.ConfigurationData.Tools.UserDisabledToolIds;
        switchedOff.Add(MATHEMATICS);

        var offered = await this.OfferAsync(CREATE_TABLE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offered.Select(definition => definition.Id), Is.EqualTo(new[] { CREATE_TABLE }));
            Assert.That(ToolSelectionRules.BuildToolPolicyPrompt(offered), Does.Not.Contain("`calculate`").And.Not.Contain("`compute_symbolically`").And.Contain("Never compute anything in your head.").And.Contain("Write every other number which has to be computed as a formula, too"), "A rule about a tool which the model does not get would only confuse it.");
        }
    }

    [Test]
    public async Task TheModelLearnsWhichFunctionsAFormulaCanUse()
    {
        var prompt = ToolSelectionRules.BuildToolPolicyPrompt(await this.OfferAsync(CREATE_TABLE));

        Assert.That(prompt, Does.Contain(string.Join(", ", TableFormulaFunctions.NAMES)), "It would write the whole table once more for a formula which is refused.");
    }

    /// <remarks>
    /// Whoever asks for another column in an Excel file would otherwise get one whose formulas became fixed numbers.
    /// </remarks>
    [Test]
    public void TheModelReadsTheFormulasOfAnExcelFileBeforeItReplacesTheFile()
    {
        var withReadFile = CreateTableTool.BuildSystemPromptInstructions(bringsSharedRules: true, offersMathematics: true, offersReadFile: true);
        var withoutReadFile = CreateTableTool.BuildSystemPromptInstructions(bringsSharedRules: true, offersMathematics: true, offersReadFile: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withReadFile, Does.Contain("read all of it with `read_file`, also one you wrote yourself").And.Contain("pass each of its `formulas` as a formula again, never its result"));
            Assert.That(withReadFile, Does.Contain("Do not replace an Excel file when one of its formulas cannot be carried over").And.Contain("Tell the user which formulas are concerned, and offer to save the table as a new file next to it."));
            Assert.That(withoutReadFile, Does.Not.Contain("`read_file`").And.Contain("no tool of this chat shows what such a file holds now. So replace only one which you wrote in this very answer."), "A rule about a tool which the model does not get would only confuse it.");
        }
    }

    [Test]
    public async Task WhoeverAsksForAnExcelFileWithoutTheToolLearnsWhatToSelect()
    {
        var alone = ToolSelectionRules.BuildToolPolicyPrompt(await this.OfferAsync(CREATE_FILES));
        var together = ToolSelectionRules.BuildToolPolicyPrompt(await this.OfferAsync(CREATE_FILES, CREATE_TABLE));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(alone, Does.Contain("No tool of this chat creates Excel files.").And.Not.Contain("`create_table`"));
            Assert.That(together, Does.Contain("Tables come from `create_table`").And.Not.Contain("No tool of this chat creates Excel files."));
        }
    }

    [Test]
    public async Task CreateTableAsksForAsMuchTrustAsTheOtherTools()
    {
        var levels = (await this.registry.GetCatalogAsync(AIStudio.Tools.Components.CHAT)).ToDictionary(item => item.Id, item => item.MinimumProviderConfidence, StringComparer.Ordinal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(levels[CREATE_TABLE], Is.EqualTo(ConfidenceLevel.MEDIUM), "The model learns the labels of the folders here as well.");
            Assert.That(levels[CREATE_TABLE], Is.EqualTo(levels[CREATE_FILES]));
        }
    }

    [Test]
    public void AnEntryBearsTheNameUnderWhichPeopleSelectIt()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.registry.GetCollectionDisplayName(CREATE_FILES), Is.EqualTo("Create & Export Files"));
            Assert.That(this.registry.GetCollectionDisplayName(ToolSelectionRules.WRITE_FILE_TOOL_ID), Is.EqualTo("Create & Export Files"), "People select a tool of a collection by selecting the collection.");
            Assert.That(this.registry.GetCollectionDisplayName(CREATE_TABLE), Is.EqualTo("Create Table"));
            Assert.That(this.registry.GetCollectionDisplayName("tool_of_a_plugin"), Is.EqualTo("tool_of_a_plugin"));
        }
    }

    [Test]
    public async Task CreateTableBringsTheSharedRulesItselfWhenTheModelSearchesItsTools()
    {
        //
        // The model may load Create Table alone, so it must not rely on the rules of the collection, which the request
        // offers as well:
        //
        var provider = ToolCapableProvider() with { CapabilityOverrides = new() { FunctionCalling = true, ContextWindowTokens = 1_000 } };
        var offer = await this.registry.GetOfferAsync(this.ContextFor(provider), [CREATE_FILES, CREATE_TABLE], mayRunTools: true);
        var alone = (await this.OfferAsync(CREATE_TABLE)).Single(definition => definition.Id == CREATE_TABLE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offer.SearchTool, Is.Not.Null);
            Assert.That(offer.Get(CREATE_TABLE)?.Definition.SystemPromptInstructions, Is.EqualTo(alone.SystemPromptInstructions));
        }
    }

    /// <summary>
    /// The tools which a request offers for a selection, all of them right away.
    /// </summary>
    /// <remarks>
    /// Together, these tools are long enough for the model to search them. What it reads then is another matter, see
    /// CreateTableBringsTheSharedRulesItselfWhenTheModelSearchesItsTools.
    /// </remarks>
    private async Task<List<ToolDefinition>> OfferAsync(params string[] selection)
    {
        this.SettingsManager.ConfigurationData.Tools.UseToolSearch = false;
        return [..(await this.registry.GetRunnableToolsAsync(this.ContextFor(ToolCapableProvider()), selection, mayRunTools: true)).Select(tool => tool.Definition)];
    }
}