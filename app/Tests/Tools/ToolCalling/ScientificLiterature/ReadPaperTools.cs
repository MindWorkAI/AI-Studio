using AIStudio.Provider;
using AIStudio.Tests.Tools.FileParts;
using AIStudio.Tests.Tools.Web;
using AIStudio.Tools.Databases.ProvenanceStore;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Builds the tool to read papers, for the tests of what it does.
/// </summary>
internal static class ReadPaperTools
{
    /// <summary>
    /// Builds the tool with a cache of its own.
    /// </summary>
    /// <param name="files">Plays the runtime and the services of the app.</param>
    /// <param name="folder">Where the cache lies.</param>
    /// <param name="provider">The database.</param>
    /// <param name="store">Keeps the texts of attached papers, or null for a chat without a store.</param>
    public static IToolImplementation Create(DownloadedFiles files, string folder, FakePaperProvider provider, ProvenanceStoreClient? store = null)
    {
        var cache = new ScholarlyDocumentCache(NullLogger<ScholarlyDocumentCache>.Instance, new ManualClock(), () => ScholarlyDocumentCache.DirectoryIn(folder), 1024 * 1024);
        var library = new PaperLibrary(cache, NullLogger<PaperLibrary>.Instance);
        var toolSettingsService = new ToolSettingsService(files.SettingsManager, files.RustService, NullLogger<ToolSettingsService>.Instance);
        var documentAttacher = new WebDocumentAttacher(files.ContextWindowRoom, NullLogger<WebDocumentAttacher>.Instance, _ => Task.FromResult(store));
        return new ReadPaperTool(new ScholarlyDatabases([provider]), library, files.SettingsManager, toolSettingsService, files.RustService, files.ContextWindowRoom, documentAttacher, files.GuardService, NullLogger<ReadPaperTool>.Instance);
    }

    /// <summary>
    /// A provider whose model has a context window of a known size.
    /// </summary>
    public static AIStudio.Settings.Provider KnownWindow(int contextWindowTokens) => AIStudio.Settings.Provider.NONE with
    {
        UsedLLMProvider = LLMProviders.SELF_HOSTED,
        IsSelfHosted = true,
        Model = new Model("model-of-a-test", "Model of a test"),
        CapabilityOverrides = new() { ContextWindowTokens = contextWindowTokens },
    };
}