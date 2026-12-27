using Markdig.Extensions.TaskLists;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Syntax;

namespace AIStudio.Tools;

/// <summary>
/// Reads the box of a task, "[ ]" or "[x]", where GitHub reads one: at the start of a list item, followed by a space.
/// </summary>
/// <remarks>
/// The parser of Markdig takes these characters for a box anywhere in a list item, so that "a[x] = 1" loses its index, and
/// a link with the text "x" its text.
/// </remarks>
internal sealed class TaskBoxParser : TaskListInlineParser
{
    /// <inheritdoc />
    public override bool Match(InlineProcessor processor, ref StringSlice slice) => IsAtStartOfItem(processor) && IsFollowedBySpace(slice) && base.Match(processor, ref slice);

    private static bool IsAtStartOfItem(InlineProcessor processor) => processor.Block?.Parent is ListItemBlock item && item[0] == processor.Block && processor.Root?.FirstChild is null;

    private static bool IsFollowedBySpace(StringSlice slice) => slice.PeekChar(3) is '\0' or ' ' or '\t' or '\r' or '\n';
}