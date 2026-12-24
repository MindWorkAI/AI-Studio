using AIStudio.Tools.OpenXml;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// A document which a tool finished in the temporary folder of AI Studio, before it goes to its place.
/// </summary>
/// <param name="document">The file. Disposing this removes it.</param>
/// <param name="issues">What the document lacks, or holds although the model did not ask for it.</param>
internal sealed class CreatedDocument(StagedDocument document, IReadOnlyList<string> issues) : IDisposable
{
    public string FilePath => document.FilePath;

    public IReadOnlyList<string> Issues => issues;

    public void Dispose() => document.Dispose();
}