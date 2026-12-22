using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Renders Markdown the way HighlightedMarkdown does, and shows actions in the header of every code
/// block which is one of the files of its message, such as a button to save that block.
/// </summary>
/// <remarks>
/// In a long answer, the export menu below the message lies far away from the code block the user is
/// reading. HighlightedMarkdown puts a header above every code block and asks for the buttons of the
/// block; we hand it ours, before its copy button.
///
/// A block finds its file by where it starts. The chat renders an answer in parts, cut around its
/// formulas, and Markdig reads each part on its own: a block knows where it starts within its part
/// only. Added to where the part starts in the answer, that is the position the file was read with.
/// A block without a file, such as a block the model never closed, gets no actions, just as the export
/// menu does not offer it. The formulas between the parts get the same actions from MathJaxBlock.
/// </remarks>
public sealed class ExportableMarkdown : HighlightedMarkdown
{
    /// <summary>
    /// The files of the message, as PlainFileExport.ExtractFiles read them out of its text. Without
    /// any, this renders exactly as MudMarkdown does.
    /// </summary>
    [Parameter]
    public IReadOnlyList<MessageFile> Files { get; set; } = [];

    /// <summary>
    /// Where Value starts in the text the files were read from.
    /// </summary>
    [Parameter]
    public int ValueStart { get; set; }

    /// <summary>
    /// What to show next to the code block of a file, for example a button to save it.
    /// </summary>
    [Parameter]
    public RenderFragment<MessageFile>? CodeBlockActions { get; set; }

    /// <summary>
    /// Finds the file which starts at a position of the text the files were read from.
    /// </summary>
    /// <param name="files">The files of the message.</param>
    /// <param name="position">Where a block starts in the text of the message.</param>
    /// <returns>The file, or null when no file starts there.</returns>
    internal static MessageFile? FileAt(IReadOnlyList<MessageFile> files, int position) => files.FirstOrDefault(file => file.Position == position);

    #region Overrides of HighlightedMarkdown

    /// <inheritdoc />
    protected override RenderFragment? GetCodeBlockActions(Markdig.Syntax.CodeBlock code) =>
        this.CodeBlockActions is not null && FileAt(this.Files, this.ValueStart + code.Span.Start) is { } file
            ? this.CodeBlockActions(file)
            : null;

    #endregion
}