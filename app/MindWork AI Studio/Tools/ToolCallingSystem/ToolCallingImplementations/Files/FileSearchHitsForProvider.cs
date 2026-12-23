using AIStudio.Tools.FileSearch;
using AIStudio.Tools.RAG;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// The files of a page which the provider may see, and what they demand of the chat, see FindFilesTool.SelectHitsForProvider.
/// </summary>
/// <param name="Hits">The files the provider may see, in the order of the page.</param>
/// <param name="LeftOutCount">How many files of the page lie in local data sources the provider may not see.</param>
/// <param name="Requirements">What the data sources of the files which remain demand of the chat; nothing for files in none.</param>
internal sealed record FileSearchHitsForProvider(IReadOnlyList<FileSearchHit> Hits, int LeftOutCount, DataSourceRequirements Requirements);