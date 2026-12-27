using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Finds where frames and shapes lie on a page, and which short texts nearby label them.
/// </summary>
/// <remarks>
/// Corporate templates often place the label of a value apart from the value in the file, e.g., the label as a
/// text box in the header and the value as a frame in the body, both at fixed positions on the page. Only their
/// positions tie them together: a label lies right above or left of its value. Templates also align a frame of
/// several labels with a frame of as many values beside it, line by line.
/// </remarks>
internal static class WordOutlineGeometry
{
    /// <summary>
    /// The height of a line whose frame states none, 13.8 points: a font of 11 points with the spacing Word uses.
    /// </summary>
    private const int LINE_HEIGHT = 276;

    /// <summary>
    /// How far a label above its value may end above it, 1.2 cm.
    /// </summary>
    private const int MAX_GAP_ABOVE = 680;

    /// <summary>
    /// How far a label left of its value may end left of it, 4 cm.
    /// </summary>
    private const int MAX_GAP_LEFT = 2268;

    /// <summary>
    /// How much two boxes may overlap and still count as lying next to each other, 2 mm, for the rounding of templates.
    /// </summary>
    private const int TOLERANCE = 113;

    /// <summary>
    /// How many labels a place gets at most.
    /// </summary>
    private const int MAX_LABELS = 2;

    /// <summary>
    /// Returns where a frame lies on the page.
    /// </summary>
    /// <param name="frame">The properties of the frame.</param>
    /// <param name="area">The page and the text area of the section which shows the frame.</param>
    /// <param name="lines">How many paragraphs the frame holds.</param>
    /// <returns>The box; null when the frame lies in relation to the text, i.e., wherever Word lays out its paragraph.</returns>
    public static WordPageBox? BoxOf(W.FrameProperties frame, WordTextArea area, int lines)
    {
        var width = WordNumbers.Read(frame.Width?.InnerText) is > 0 and var statedWidth ? statedWidth : area.ColumnWidth;
        var height = WordNumbers.Read(frame.Height?.InnerText) is > 0 and var statedHeight ? statedHeight : LINE_HEIGHT * Math.Max(1, lines);

        var horizontalAnchor = frame.HorizontalPosition?.InnerText ?? "text";
        var (horizontalStart, horizontalSize) = horizontalAnchor switch
        {
            "page" => new AxisArea(0, area.PageWidth),

            _ => new AxisArea(area.Left + area.Gutter, area.PageWidth - area.Left - area.Gutter - area.Right),
        };

        var verticalAnchor = frame.VerticalPosition?.InnerText ?? "margin";
        if (verticalAnchor is "text")
            return null;

        var (verticalStart, verticalSize) = verticalAnchor switch
        {
            "page" => new AxisArea(0, area.PageHeight),

            _ => new AxisArea(area.Top, area.PageHeight - area.Top - area.Bottom),
        };

        var left = PlaceOf(horizontalStart, horizontalSize, width, WordNumbers.Read(frame.X?.InnerText), frame.XAlign?.InnerText) ?? horizontalStart;
        var top = PlaceOf(verticalStart, verticalSize, height, WordNumbers.Read(frame.Y?.InnerText), frame.YAlign?.InnerText);
        return top is { } y ? new WordPageBox(left, y, width, height) : null;
    }

    /// <summary>
    /// Returns where a shape lies on the page.
    /// </summary>
    /// <param name="anchor">The shape.</param>
    /// <param name="area">The page and the text area of the section which shows the shape.</param>
    /// <returns>The box; null when the shape lies in relation to a paragraph, or states no position.</returns>
    public static WordPageBox? BoxOf(DW.Anchor anchor, WordTextArea area) => WordShapes.PageBoundsOf(anchor, area) is { } bounds
        ? new WordPageBox(ToTwips(bounds.Left), ToTwips(bounds.Top), ToTwips(bounds.Width), ToTwips(bounds.Height))
        : null;

    /// <summary>
    /// Returns the texts which label a place, nearest first: labels right above it, or left of it on the same height.
    /// </summary>
    /// <param name="box">Where the place lies.</param>
    /// <param name="surface">The pages the place shows on.</param>
    /// <param name="labels">The labels of the template.</param>
    /// <returns>The texts.</returns>
    public static List<string> LabelsOf(WordPageBox box, string surface, IEnumerable<WordOutlineLabel> labels)
    {
        var candidates = new List<LabelCandidate>();
        foreach (var label in labels.Where(candidate => candidate.Surface == surface && candidate.Text.Length > 0))
        {
            var overlapsHorizontally = label.Box.Left < box.Right - TOLERANCE && label.Box.Right > box.Left + TOLERANCE;
            var gapAbove = box.Top - label.Box.Bottom;
            if (overlapsHorizontally && gapAbove >= -TOLERANCE && gapAbove <= MAX_GAP_ABOVE)
            {
                candidates.Add(new LabelCandidate(label.Text, Math.Max(0, gapAbove)));
                continue;
            }

            var overlapsVertically = label.Box.Top < box.Bottom - TOLERANCE && label.Box.Bottom > box.Top + TOLERANCE;
            var gapLeft = box.Left - label.Box.Right;
            if (overlapsVertically && gapLeft >= -TOLERANCE && gapLeft <= MAX_GAP_LEFT)
                candidates.Add(new LabelCandidate(label.Text, Math.Max(0, gapLeft)));
        }

        return candidates.OrderBy(candidate => candidate.Distance).Select(candidate => candidate.Text).Distinct().Take(MAX_LABELS).ToList();
    }

    /// <summary>
    /// Returns the label which labels a frame of several lines line by line: a label of several lines left of it which starts at the same height.
    /// </summary>
    /// <remarks>
    /// Line i of the label labels line i of the frame, see <see cref="WordOutlineLabel.Lines"/>.
    /// </remarks>
    /// <param name="box">Where the frame lies.</param>
    /// <param name="lines">How many lines the frame has.</param>
    /// <param name="surface">The pages the frame shows on.</param>
    /// <param name="labels">The labels of the template.</param>
    /// <returns>The label; null when no label lines up with the frame.</returns>
    public static WordOutlineLabel? LineLabelOf(WordPageBox box, int lines, string surface, IEnumerable<WordOutlineLabel> labels)
    {
        if (lines < 2)
            return null;

        return labels
            .Where(label => label.Surface == surface && label.Lines.Count >= 2 && label.Lines.Count(line => line.Trim().Length > 0) >= 2)
            .Where(label => Math.Abs(label.Box.Top - box.Top) <= TOLERANCE && label.Box.Right <= box.Left + TOLERANCE && box.Left - label.Box.Right <= MAX_GAP_LEFT)
            .OrderBy(label => box.Left - label.Box.Right)
            .FirstOrDefault();
    }

    /// <summary>
    /// Returns where something starts within the area it is placed in, in twentieths of a point.
    /// </summary>
    private static int? PlaceOf(int start, int size, int extent, int? offset, string? alignment)
    {
        if (offset is { } distance)
            return start + distance;

        return alignment switch
        {
            "left" or "top" or "inside" => start,
            "center" => start + (size - extent) / 2,
            "right" or "bottom" or "outside" => start + size - extent,

            _ => null,
        };
    }

    private static int ToTwips(long emu) => (int)(emu / WordTextArea.EMU_PER_TWIP);

    /// <summary>
    /// Where an area starts along one axis of the page, and how long it is, in twentieths of a point.
    /// </summary>
    private readonly record struct AxisArea(int Start, int Size);

    /// <summary>
    /// A label of a place, and how far it lies from the place, in twentieths of a point.
    /// </summary>
    private readonly record struct LabelCandidate(string Text, int Distance);
}