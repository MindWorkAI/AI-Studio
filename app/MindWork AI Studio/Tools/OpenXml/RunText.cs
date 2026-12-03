using System.Text;

using DocumentFormat.OpenXml;

namespace AIStudio.Tools.OpenXml;

/// <summary>
/// The text of the runs of a paragraph, with the text element each character comes from, so that a range of it can be
/// found across runs, e.g., a placeholder which the spell checker of Word split into three runs.
/// </summary>
/// <remarks>
/// Only text which a range may span counts: the plain text of the runs which are children of the paragraph itself.
/// Everything else which shows in the paragraph, e.g., a tab, a line break, a field, a link, or a tracked change,
/// becomes a BOUNDARY, which no range of letters crosses. Marks of ranges, such as bookmarks, take no place at all.
/// Each format brings its own reader of runs, e.g., WordRunText.
/// </remarks>
internal sealed class RunText
{
    /// <summary>
    /// The character which stands for what shows in a paragraph but is no plain text of a run.
    /// </summary>
    public const char BOUNDARY = '￼';

    private readonly StringBuilder text = new();
    private readonly List<RunTextPiece> pieces = [];

    /// <summary>
    /// The text of the paragraph, with a BOUNDARY for everything which is no plain text of a run.
    /// </summary>
    public string Text => this.text.ToString();

    /// <summary>
    /// The text elements, in their order.
    /// </summary>
    public IReadOnlyList<RunTextPiece> Pieces => this.pieces;

    /// <summary>
    /// Adds the text of a text element of a run.
    /// </summary>
    public void Add(OpenXmlLeafTextElement element)
    {
        this.pieces.Add(new RunTextPiece(element, this.text.Length));
        this.text.Append(element.Text);
    }

    /// <summary>
    /// Adds something which shows but is no plain text of a run.
    /// </summary>
    public void AddBoundary()
    {
        if (this.text.Length is 0 || this.text[^1] != BOUNDARY)
            this.text.Append(BOUNDARY);
    }

    /// <summary>
    /// Returns the text elements which a range of the text touches, in their order.
    /// </summary>
    /// <param name="start">Where the range starts.</param>
    /// <param name="length">How many characters it takes.</param>
    public List<RunTextPiece> PiecesOf(int start, int length) => this.pieces.Where(piece => piece.End > start && piece.Start < start + length).ToList();
}