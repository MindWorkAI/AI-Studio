using AIStudio.Tools.TemplatePlaceholders;

using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// A slot which the reader of the outline of a Word template found, before it gets its ID and its labels.
/// </summary>
internal sealed class WordPendingSlot
{
    public required WordSlotKind Kind { get; init; }

    public required string Type { get; init; }

    public required WordOutlineContext Context { get; init; }

    public string? Style { get; init; }

    public string Sample { get; set; } = string.Empty;

    public string? Name { get; init; }

    public string? Hint { get; init; }

    public List<string>? Choices { get; init; }

    public int? MaxLength { get; init; }

    public int Lines { get; set; } = 1;

    /// <summary>
    /// Whether the slot takes no more lines than it has, e.g., a frame of a fixed height.
    /// </summary>
    public bool HasFixedLines { get; init; }

    /// <summary>
    /// Where the slot lies on the page; null when that is not known.
    /// </summary>
    public WordPageBox? Box { get; set; }

    /// <summary>
    /// The text which labels the slot without its position, e.g., the text before it in its paragraph or the cell left of it.
    /// </summary>
    public string? InlineLabel { get; init; }

    /// <summary>
    /// The number of the row of a cell, starting with 1; null for a slot which is no cell.
    /// </summary>
    public int? TableRow { get; init; }

    /// <summary>
    /// Ties occurrences of the same value together, e.g., fields of the same document property; null for a slot of its own.
    /// </summary>
    public string? GroupKey { get; init; }

    /// <summary>
    /// The frame which holds the slot, and the line of it; null outside a frame.
    /// </summary>
    public WordFrameGroup? Frame { get; set; }

    public int FrameLine { get; set; }

    public List<OpenXmlElement> Elements { get; } = [];

    public List<WordField> Fields { get; } = [];

    public List<W.Paragraph> Paragraphs { get; } = [];

    public W.BookmarkEnd? BookmarkEnd { get; init; }

    /// <summary>
    /// Where a placeholder lies in the plain text of the runs of its paragraph, see WordRunText; null for any other slot,
    /// and for a placeholder whose runs do not hold it as plain text, e.g., one across a link.
    /// </summary>
    public PlaceholderMarker? Marker { get; init; }

    /// <summary>
    /// Whether a placeholder is all the visible text of its paragraph.
    /// </summary>
    public bool IsAlone { get; init; }

    /// <summary>
    /// The labels of the slot, nearest first; set once all labels of the template are known.
    /// </summary>
    public List<string> Labels { get; } = [];
}