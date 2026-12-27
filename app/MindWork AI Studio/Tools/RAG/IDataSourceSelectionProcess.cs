using AIStudio.Chat;
using AIStudio.Provider;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.RAG;

public interface IDataSourceSelectionProcess
{
    /// <summary>
    /// How is the RAG process called?
    /// </summary>
    public string TechnicalName { get; }

    /// <summary>
    /// How is the RAG process called in the UI?
    /// </summary>
    public string UIName { get; }

    /// <summary>
    /// How works the RAG process?
    /// </summary>
    public string Description { get; }
    
    /// <summary>
    /// Starts the data source selection process.
    /// </summary>
    /// <param name="provider">The LLM provider. Used as the fallback of the AI operation which selects data sources.</param>
    /// <param name="lastUserPrompt">The last prompt that was issued by the user.</param>
    /// <param name="chatThread">The chat thread.</param>
    /// <param name="dataSources">The allowed data sources yielded by the data source service.</param>
    /// <param name="reportingScope">The action the answer belongs to, which reports what the filter removes and keeps it for the answer.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns></returns>
    public Task<DataSelectionResult> SelectDataSourcesAsync(IProvider provider, IContent lastUserPrompt, ChatThread chatThread, AllowedSelectedDataSources dataSources, PromptInjectionReportingScope reportingScope, CancellationToken token = default);
}