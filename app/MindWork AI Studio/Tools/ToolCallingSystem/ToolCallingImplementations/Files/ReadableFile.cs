using AIStudio.Tools.FileSearch;
using AIStudio.Tools.RAG;
using AIStudio.Tools.Security;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// What a Files tool which reads text reads for a file: the file itself, or the transcript of a recording.
/// </summary>
/// <param name="TextPath">The full path of the file to read, which the user may never have seen when it is a transcript.</param>
/// <param name="IsTranscript">Whether the text is the transcript of the file.</param>
/// <param name="DataSources">What the data sources demand which hold the file, or a transcript next to it.</param>
internal sealed record ReadableFile(string TextPath, bool IsTranscript, DataSourceRequirements DataSources)
{
    /// <summary>
    /// The format which the results name for a transcript, so that the model does not take it for a text file.
    /// </summary>
    private const string TRANSCRIPT_FORMAT = "transcript";

    /// <summary>
    /// The format to name to the model.
    /// </summary>
    /// <param name="format">The format the runtime read the text as.</param>
    public string FormatOf(string format) => this.IsTranscript ? TRANSCRIPT_FORMAT : format;

    /// <summary>
    /// What to read, reported to the user under the file they know, also when it is the transcript of that file.
    /// </summary>
    /// <param name="file">The file the model named.</param>
    public FileToRead ToRead(FileSearchFile file) => new(this.TextPath, PromptInjectionSource.FileContent(file.FullPath), this.IsTranscript ? TRANSCRIPT_FORMAT : null);
}