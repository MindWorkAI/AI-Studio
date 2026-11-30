using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// A frame of a Word document: consecutive paragraphs with the same frame properties, which Word places together at a
/// fixed position, one line each.
/// </summary>
/// <param name="frame">The frame properties of its paragraphs, their own or those of their style.</param>
/// <param name="context">Where the frame is.</param>
/// <param name="slotIndex">How many slots the reader had found when the frame started, so that the slots of its text go there.</param>
internal sealed class WordFrameGroup(W.FrameProperties frame, WordOutlineContext context, int slotIndex)
{
    public int SlotIndex { get; } = slotIndex;

    public W.FrameProperties Frame { get; } = frame;

    public WordOutlineContext Context { get; } = context;

    /// <summary>
    /// The paragraphs of the frame, in their order.
    /// </summary>
    public List<W.Paragraph> Lines { get; } = [];

    /// <summary>
    /// Which lines hold a slot of their own, e.g., a form field; the others hold the text of the frame.
    /// </summary>
    public HashSet<int> LinesWithSlots { get; } = [];

    /// <summary>
    /// Where the frame lies on the page; null when that is not known.
    /// </summary>
    public WordPageBox? Box => WordOutlineGeometry.BoxOf(this.Frame, this.Context.Area, this.Lines.Count);

    /// <summary>
    /// Whether a paragraph belongs to this frame, i.e., has the same frame properties.
    /// </summary>
    public bool Takes(W.FrameProperties other) => other.OuterXml == this.Frame.OuterXml;
}