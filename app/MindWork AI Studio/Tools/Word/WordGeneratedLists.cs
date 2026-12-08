using System.Text;

using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Finds the lists which Word generates from the document itself: tables of contents, also those of figures and of
/// tables, tables of authorities, and indexes.
/// </summary>
/// <remarks>
/// Such a list is a field whose result Word computes anew whenever it updates the fields of the document, from the
/// headings, the captions, or the entries which the text marks. A template keeps it in every document, so no region
/// may take it, and a filled template keeps its field without the entries of the sample text. Its result often runs
/// across many paragraphs of the body, some of them without any mark of the field, and sometimes within a content
/// control; all of them belong to the list. A bibliography is no such list: Word fills it from the sources which the
/// template stores, i.e., from those of its samples.
/// </remarks>
internal static class WordGeneratedLists
{
    /// <summary>
    /// The kinds of fields whose result is such a list.
    /// </summary>
    public static readonly HashSet<string> FIELD_KINDS = new(StringComparer.OrdinalIgnoreCase) { "TOC", "TOA", "INDEX" };

    /// <summary>
    /// Whether the instruction of a field asks for such a list, e.g., <c>TOC \o "1-3"</c> or <c>TOC \c "Figure"</c>.
    /// </summary>
    /// <param name="instruction">The instruction of the field.</param>
    /// <returns>Whether Word generates the result of the field from the document.</returns>
    public static bool IsListField(string instruction) => WordFieldInstruction.TokensOf(instruction) is [var kind, ..] && FIELD_KINDS.Contains(kind);

    /// <summary>
    /// Returns for each block whether it belongs to such a list: whether the field of a list starts, runs, or ends in it.
    /// </summary>
    /// <param name="blocks">The blocks of the body, in their order.</param>
    /// <returns>For each block, whether it belongs to a list.</returns>
    public static bool[] BlocksOf(IReadOnlyList<OpenXmlElement> blocks)
    {
        var belongs = new bool[blocks.Count];
        var open = new Stack<OpenField>();
        var openLists = 0;
        for (var index = 0; index < blocks.Count; index++)
        {
            // A block within the result of a list, e.g., an entry without any mark of the field:
            if (openLists > 0)
                belongs[index] = true;

            foreach (var element in ElementsOf(blocks[index]))
            {
                switch (element)
                {
                    case W.SimpleField simple when IsListField(simple.Instruction?.Value ?? string.Empty):
                        belongs[index] = true;
                        break;

                    case W.FieldChar mark when mark.FieldCharType?.Value == W.FieldCharValues.Begin:
                        open.Push(new OpenField(index));
                        break;

                    case W.FieldCode code when open.Count > 0 && !open.Peek().IsSeparated:
                        open.Peek().Instruction.Append(code.Text);
                        break;

                    case W.FieldChar mark when mark.FieldCharType?.Value == W.FieldCharValues.Separate && open.Count > 0 && !open.Peek().IsSeparated:
                        var separated = open.Peek();
                        separated.IsSeparated = true;
                        if (IsListField(separated.Instruction.ToString()))
                        {
                            separated.IsList = true;
                            openLists++;
                            MarkFrom(belongs, separated.FirstBlock, index);
                        }

                        break;

                    case W.FieldChar mark when mark.FieldCharType?.Value == W.FieldCharValues.End && open.Count > 0:
                        var ended = open.Pop();
                        if (ended.IsList)
                            openLists--;
                        else if (!ended.IsSeparated && IsListField(ended.Instruction.ToString()))
                            MarkFrom(belongs, ended.FirstBlock, index);

                        break;
                }
            }
        }

        return belongs;
    }

    private static void MarkFrom(bool[] belongs, int first, int last)
    {
        for (var index = first; index <= last; index++)
            belongs[index] = true;
    }

    /// <summary>
    /// Returns what a block holds, in its order, without deleted text and without the copies of shapes in their older
    /// markup, whose marks of fields would count twice.
    /// </summary>
    /// <remarks>
    /// The marks of fields within deleted text count all the same: the field stays as long as nobody accepts the
    /// change, and a list whose end mark was deleted would otherwise take every block after it. Its instruction does
    /// not count, so a deleted list is no list. Text which was moved away is left out as a whole, since the place it
    /// moved to holds the same marks.
    /// </remarks>
    private static IEnumerable<OpenXmlElement> ElementsOf(OpenXmlElement element)
    {
        foreach (var child in element.ChildElements)
        {
            if (child is W.DeletedRun deleted)
            {
                foreach (var mark in deleted.Descendants<W.FieldChar>().Where(mark => !mark.Ancestors<AlternateContentFallback>().Any()))
                    yield return mark;

                continue;
            }

            if (child is W.MoveFromRun or AlternateContentFallback)
                continue;

            yield return child;
            foreach (var descendant in ElementsOf(child))
                yield return descendant;
        }
    }

    /// <summary>
    /// A field whose end is still to come, while the blocks are read.
    /// </summary>
    /// <param name="firstBlock">The index of the block in which the field begins.</param>
    private sealed class OpenField(int firstBlock)
    {
        public int FirstBlock { get; } = firstBlock;

        public StringBuilder Instruction { get; } = new();

        public bool IsSeparated { get; set; }

        public bool IsList { get; set; }
    }
}