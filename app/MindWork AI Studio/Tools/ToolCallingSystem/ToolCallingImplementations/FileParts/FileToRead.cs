using AIStudio.Tools.FileReading;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// The file which a tool lets FilePartReader read or FilePhraseSearcher search.
/// </summary>
/// <param name="Path">The full path of the file. It reaches neither the result nor a refusal, so the tool names the file to the model in its own way.</param>
/// <param name="ReportAs">Under which source the user hears about what the prompt injection filter removed: what the user knows, such as the file they own or the web address a file came from.</param>
/// <param name="FormatName">The format to name to the model instead of the one the runtime read the file as, or null to name that one.</param>
internal sealed record FileToRead(string Path, PromptInjectionSource ReportAs, string? FormatName = null)
{
    /// <summary>
    /// The facts about the file to go on with, under the format to name to the model.
    /// </summary>
    /// <param name="facts">The facts of the runtime about what it read.</param>
    public FileFacts FactsOf(FileFacts facts) => this.FormatName is { } formatName ? facts with { Format = formatName } : facts;
}