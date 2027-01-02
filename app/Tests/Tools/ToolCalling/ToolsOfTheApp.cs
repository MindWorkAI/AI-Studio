using AIStudio.Settings;
using AIStudio.Tools;
using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.AgentMode;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.CalculationResults;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Charts;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.MailboxChanges;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mailboxes;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature.Arxiv;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.SemanticSearch;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch.SearXNG;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch.Staan;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch.Tavily;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;
using AIStudio.Tools.Web;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// The real tools of the app, for tests which read what the tools say about themselves.
/// </summary>
/// <remarks>
/// No call of these tools runs: the services they work with are missing.
/// </remarks>
internal static class ToolsOfTheApp
{
    /// <summary>
    /// The tools of the app, as Program.cs registers them.
    /// </summary>
    /// <param name="settingsManager">The settings the tools read.</param>
    /// <param name="toolSettingsService">The settings service the tools which read settings of others ask.</param>
    public static IToolImplementation[] CreateTools(SettingsManager settingsManager, ToolSettingsService toolSettingsService)
    {
        var retrievalService = new MailboxRetrievalService(settingsManager, null!, null!, NullLogger<MailboxRetrievalService>.Instance);
        var computationService = new MathComputationService(NullLogger<MathComputationService>.Instance);
        var scholarlyDatabases = new ScholarlyDatabases([new ArxivDatabase(new WebPageRetrievalService(new HTMLParser()), NullLogger<ArxivDatabase>.Instance)]);
        return
        [
            new ReadWebPageTool(null!, null!, toolSettingsService, NullLogger<ReadWebPageTool>.Instance),
            new ConfluenceSearchTool(null!, null!, toolSettingsService, null!),
            new WebSearchTool([new SearXNGSearchBackend(), new StaanSearchBackend(), new TavilySearchBackend()], null!, null!, NullLogger<WebSearchTool>.Instance),
            new SemanticSearchTool(settingsManager, null!, null!, null!, NullLogger<SemanticSearchTool>.Instance),
            new AskAboutAttachedImageTool(null!, null!, null!, NullLogger<AskAboutAttachedImageTool>.Instance),
            new SearchMailsTool(settingsManager, retrievalService, null!, null!, null!, NullLogger<SearchMailsTool>.Instance),
            new ReadMailTool(settingsManager, retrievalService, null!, null!, NullLogger<ReadMailTool>.Instance),
            new CheckMailTrustTool(settingsManager, retrievalService, null!, null!, NullLogger<CheckMailTrustTool>.Instance),
            new CountMailsTool(settingsManager, retrievalService, null!, null!, NullLogger<CountMailsTool>.Instance),
            new ListMailFoldersTool(settingsManager, retrievalService, null!, null!, NullLogger<ListMailFoldersTool>.Instance),
            new MarkMailsTool(settingsManager, retrievalService, null!, NullLogger<MarkMailsTool>.Instance),
            new MoveMailsTool(settingsManager, retrievalService, null!, NullLogger<MoveMailsTool>.Instance),
            new DeleteMailsTool(settingsManager, retrievalService, null!, NullLogger<DeleteMailsTool>.Instance),
            new CreateMailFolderTool(settingsManager, retrievalService, null!, null!, NullLogger<CreateMailFolderTool>.Instance),
            new RenameMailFolderTool(settingsManager, retrievalService, null!, null!, NullLogger<RenameMailFolderTool>.Instance),
            new CalculateTool(computationService),
            new ComputeSymbolicallyTool(computationService, NullLogger<ComputeSymbolicallyTool>.Instance),
            new LinearAlgebraTool(computationService, null!, null!, NullLogger<LinearAlgebraTool>.Instance),
            new LookUpFormulaTool(computationService),
            new FinancialMathematicsTool(computationService),
            new AmortizationScheduleTool(computationService),
            new DepreciationScheduleTool(computationService),
            new ReadResultTool(null!),
            new ShowResultTool(),
            new RenderChartTool(),
            new FindFilesTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, NullLogger<FindFilesTool>.Instance),
            new GetFileOutlineTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, null!, NullLogger<GetFileOutlineTool>.Instance),
            new ReadFileTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, null!, NullLogger<ReadFileTool>.Instance),
            new SearchInFileTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, null!, NullLogger<SearchInFileTool>.Instance),
            new ReadImageTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), settingsManager, null!, null!, null!, NullLogger<ReadImageTool>.Instance),
            new TranscribeMediaTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, null!, NullLogger<TranscribeMediaTool>.Instance),
            new WriteFileTool(toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), NullLogger<WriteFileTool>.Instance),
            new CreateDocumentTool(null!, toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, null!, NullLogger<CreateDocumentTool>.Instance),
            new CreateTableTool(settingsManager, toolSettingsService, new DefaultWriteFolder(null, LinuxPackageType.FLATPAK), null!, null!, null!, NullLogger<CreateTableTool>.Instance),
            new DescribeDocumentTemplateTool(settingsManager, null!, NullLogger<DescribeDocumentTemplateTool>.Instance),
            new SearchLiteratureTool(scholarlyDatabases, settingsManager, null!, NullLogger<SearchLiteratureTool>.Instance),
            new ReadPaperTool(scholarlyDatabases, null!, settingsManager, toolSettingsService, null!, null!, null!, NullLogger<ReadPaperTool>.Instance),
            new SearchToolsTool(),
            new SubmitPlanTool(settingsManager, null!),
            new SubmitReportTool(settingsManager, null!),
            new DelegateTasksTool(settingsManager, null!, null!),
            new UpdatePlanStepTool(settingsManager),
            new AskUserTool(settingsManager),
            new ReadMaterialTool(settingsManager, null!, null!),
            new ListMaterialsTool(settingsManager, null!, null!),
        ];
    }

    /// <summary>
    /// The collections of the app, as Program.cs registers them.
    /// </summary>
    public static IToolCollection[] CreateCollections() => [new MailboxToolCollection(), new MailboxChangeToolCollection(), new MathematicsToolCollection(), new BusinessMathematicsToolCollection(), new FilesToolCollection(), new FileWritingToolCollection(), new ScientificLiteratureToolCollection()];
}