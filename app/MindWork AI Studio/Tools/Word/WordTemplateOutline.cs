namespace AIStudio.Tools.Word;

/// <summary>
/// What a model learns about a Word template: the places an export may fill, the blocks of its body, and its sections.
/// </summary>
/// <remarks>
/// <see cref="WordTemplateOutlineReader"/> reads the outline from the template, the same way each time, so that the
/// IDs of the slots and blocks name the same places whenever the same file is read. The outline holds only text and
/// numbers, never the XML of the template: a model deals with what a place means, while AI Studio finds out where
/// the places are, which label belongs to which value, and how to write into them.
/// </remarks>
public sealed record WordTemplateOutline
{
    /// <summary>
    /// The version of the way AI Studio reads the outline. A stored analysis of an outline read another way is no longer valid.
    /// </summary>
    public const int VERSION = 10;

    /// <summary>
    /// The language the template states for its text, e.g., "de-DE"; null when it states none.
    /// </summary>
    public string? Language { get; set; }

    /// <summary>
    /// The sections of the template, in their order.
    /// </summary>
    public List<WordOutlineSection> Sections { get; set; } = [];

    /// <summary>
    /// The places an export may fill, in the order of the template: the body first, then the headers and footers.
    /// </summary>
    public List<WordOutlineSlot> Slots { get; set; } = [];

    /// <summary>
    /// The blocks of the body, in their order.
    /// </summary>
    public List<WordOutlineBlock> Blocks { get; set; } = [];

    /// <summary>
    /// How many blocks at the end of the body the outline leaves out, because the template has too many; null for none.
    /// </summary>
    /// <remarks>
    /// An analysis of such an outline would leave the sample text of these blocks in every document, so a template
    /// which needs one gets none, see DocumentTemplateAnalysisIssue.TEMPLATE_TOO_LONG.
    /// </remarks>
    public int? OmittedBlocks { get; set; }
}