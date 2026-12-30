using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// A part of a file as a tool returns it: filtered, and no more than fits into the context window, see FilePartReader.
/// </summary>
/// <param name="Facts">The facts about the file.</param>
/// <param name="Content">The content as the model reads it, see FilePartText.Write.</param>
/// <param name="Sections">The same content by its ranges, one passage each for the user, see FilePartText.SectionsOf.</param>
/// <param name="Formulas">The formulas behind the rows of the content, or null when there are none or nobody asked for them.</param>
/// <param name="Next">The part which follows, or null when the file ends with this one.</param>
/// <param name="Issues">What the model learns about the part besides its content, such as pages which could not be read.</param>
internal sealed record FilePartContent(FileFacts Facts, string Content, IReadOnlyList<FilePartSection> Sections, FileFormulas? Formulas, FilePartRequest? Next, IReadOnlyList<string> Issues)
{
    /// <summary>
    /// The ranges of units the content holds, none for a file without units, such as a web page.
    /// </summary>
    public IReadOnlyList<FilePartRange> Ranges => [..this.Sections.Select(section => section.Range).OfType<FilePartRange>()];
}