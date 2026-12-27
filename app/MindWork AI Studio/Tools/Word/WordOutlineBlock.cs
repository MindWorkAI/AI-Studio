using System.Text.Json.Serialization;

namespace AIStudio.Tools.Word;

/// <summary>
/// A paragraph, table, or content control at the top level of the body of a Word template, as a model reads it in
/// the outline of the template.
/// </summary>
/// <remarks>
/// A model names the parts of the body which take the content of an export as ranges of these blocks. A switch which
/// is off is left out of the JSON, so that the outline of a long template stays short.
/// </remarks>
public sealed record WordOutlineBlock
{
    /// <summary>
    /// The ID of the block, e.g., "B4", in the order of the body.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// What the block is.
    /// </summary>
    public WordBlockKind Kind { get; set; }

    /// <summary>
    /// The name of the style of the block, as Word names it, or the name of the content control; null for the default style.
    /// </summary>
    public string? Style { get; set; }

    /// <summary>
    /// The beginning of the text of the block; null when it shows none, when it continues a run of blocks of the same
    /// style, or for a table, whose rows show its text.
    /// </summary>
    public string? Preview { get; set; }

    /// <summary>
    /// The rows and columns of a table; null for any other block.
    /// </summary>
    public WordOutlineTable? Table { get; set; }

    /// <summary>
    /// The names of the placeholders of AI Studio which the block holds, also in its cells, e.g., "meeting.date"; null
    /// for a block without one, and in every outline but the one which the analysis of a partly prepared template
    /// reads, see PlaceholderStructure.ForAnalysis.
    /// </summary>
    /// <remarks>
    /// The names come from the catalog, never from the template. AI Studio fills such a block itself, so no region may take it.
    /// </remarks>
    public List<string>? Placeholders { get; set; }

    /// <summary>
    /// The number of the section which holds the block, starting with 1.
    /// </summary>
    public int Section { get; set; }

    /// <summary>
    /// The level of a heading, starting with 1; null for a block which is no heading.
    /// </summary>
    public int? HeadingLevel { get; set; }

    /// <summary>
    /// Whether the block ends its section.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool EndsSection { get; set; }

    /// <summary>
    /// Whether the block ends a page, or starts on a new one.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool BreaksPage { get; set; }

    /// <summary>
    /// Whether the block ends a column, so that the text after it continues in the next column of its section.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool BreaksColumn { get; set; }

    /// <summary>
    /// Whether the block lies on the first page, as far as the template states where pages end.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsOnFirstPage { get; set; }

    /// <summary>
    /// Whether the block shows no text, e.g., an empty paragraph which keeps space free; it may still hold a shape or
    /// a picture.
    /// </summary>
    /// <remarks>
    /// Without this switch, an empty block would look like one which continues a run of blocks of the same style,
    /// since neither shows a preview.
    /// </remarks>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsEmpty { get; set; }

    /// <summary>
    /// Whether the block belongs to a list which Word generates from the document, e.g., a table of contents, see
    /// <see cref="WordGeneratedLists"/>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsGenerated { get; set; }

    /// <summary>
    /// Returns the ID of a block of the body, e.g., "B4".
    /// </summary>
    /// <param name="index">The index of the block among those of the body, starting with 0.</param>
    /// <returns>The ID.</returns>
    internal static string IdOf(int index) => $"B{WordNumbers.Write(index + 1)}";

    /// <summary>
    /// Returns the index of the block of the body which an ID names, also of one which the outline leaves out, see
    /// WordTemplateOutline.OmittedBlocks.
    /// </summary>
    /// <param name="id">The ID, e.g., "B4"; null for none.</param>
    /// <returns>The index, starting with 0; null when the text is no ID of a block, e.g., "B04".</returns>
    internal static int? IndexOfId(string? id) => id is ['B', .. var number] && WordNumbers.TryRead(number, out var position) && position > 0 && WordNumbers.Write(position) == number ? position - 1 : null;
}