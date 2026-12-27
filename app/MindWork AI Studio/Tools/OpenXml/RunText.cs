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

    /// <summary>
    /// The local name of the properties of a run, <c>w:rPr</c> in Word and <c>a:rPr</c> in PowerPoint.
    /// </summary>
    private const string PROPERTIES = "rPr";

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

    /// <summary>
    /// Replaces a range of the text, e.g., a placeholder, by new runs where the range starts.
    /// </summary>
    /// <remarks>
    /// The runs which held the range lose its characters, and a run left without content goes. What follows the range
    /// in the run where it starts moves into a copy of that run behind the new runs, so that the text keeps its order
    /// and its look. Marks of ranges, such as bookmarks, stay where they are. The text is no longer valid afterward.
    /// </remarks>
    /// <param name="start">Where the range starts; it has to lie within plain text, see Text.</param>
    /// <param name="length">How many characters it takes.</param>
    /// <param name="newRuns">Makes the new runs from the run where the range starts, e.g., with its properties; none to remove the range.</param>
    /// <param name="textChanged">Learns about each text element whose text changed, e.g., to keep its spaces; null for nobody.</param>
    /// <returns>Whether the range lay within the plain text, so that it could be replaced.</returns>
    public bool Replace(int start, int length, Func<OpenXmlElement, IReadOnlyList<OpenXmlElement>> newRuns, Action<OpenXmlLeafTextElement>? textChanged = null)
    {
        var touched = this.PiecesOf(start, length);
        var end = start + length;
        if (touched.Count is 0 || touched[0].Start > start || touched[^1].End < end || !IsContiguous(touched))
            return false;

        var first = touched[0];
        if (first.Element.Parent is not { } firstRun)
            return false;

        var created = newRuns(firstRun);

        // The characters of the range go from every text element after the first:
        foreach (var piece in touched.Skip(1))
        {
            var pieceText = piece.Element.Text;
            piece.Element.Text = pieceText[(Math.Min(end, piece.End) - piece.Start)..];
            textChanged?.Invoke(piece.Element);
            RemoveIfEmpty(piece.Element, firstRun);
        }

        // What follows the range within the first run moves behind the new runs, in a copy of that run:
        var firstText = first.Element.Text;
        var rest = firstRun.CloneNode(false);
        if (firstRun.FirstChild is { LocalName: PROPERTIES } properties)
            rest.AppendChild(properties.CloneNode(true));

        var suffix = firstText[(Math.Min(end, first.End) - first.Start)..];
        if (suffix.Length > 0)
        {
            var suffixElement = (OpenXmlLeafTextElement)first.Element.CloneNode(true);
            suffixElement.Text = suffix;
            rest.AppendChild(suffixElement);
            textChanged?.Invoke(suffixElement);
        }

        foreach (var child in first.Element.ElementsAfter().ToList())
        {
            child.Remove();
            rest.AppendChild(child);
        }

        first.Element.Text = firstText[..(start - first.Start)];
        textChanged?.Invoke(first.Element);
        if (first.Element.Text.Length is 0)
            first.Element.Remove();

        var anchor = firstRun;
        foreach (var run in created)
        {
            anchor.InsertAfterSelf(run);
            anchor = run;
        }

        if (HasContent(rest))
            anchor.InsertAfterSelf(rest);

        if (!HasContent(firstRun))
            firstRun.Remove();

        return true;
    }

    private static bool HasContent(OpenXmlElement run) => run.ChildElements.Any(child => child.LocalName != PROPERTIES);

    /// <summary>
    /// Whether text elements follow each other without anything between them, such as a tab or a field.
    /// </summary>
    private static bool IsContiguous(List<RunTextPiece> pieces)
    {
        for (var index = 1; index < pieces.Count; index++)
            if (pieces[index - 1].End != pieces[index].Start)
                return false;

        return true;
    }

    private static void RemoveIfEmpty(OpenXmlLeafTextElement element, OpenXmlElement firstRun)
    {
        if (element.Text.Length > 0)
            return;

        var run = element.Parent;
        element.Remove();
        if (run is not null && run != firstRun && !HasContent(run))
            run.Remove();
    }
}