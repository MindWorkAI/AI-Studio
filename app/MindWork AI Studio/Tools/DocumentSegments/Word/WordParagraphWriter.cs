using System.Text;

using AIStudio.Tools.OpenXml;

using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.DocumentSegments.Word;

/// <summary>
/// Puts a paragraph of a Word document together again around its new words.
/// </summary>
/// <remarks>
/// The properties of the paragraph stay, and so do all elements its tags stand for: the writer moves them into
/// the new paragraph rather than copying them, so that a text box keeps the new words of its own paragraphs,
/// whichever paragraph is written first. New words get the formatting of their innermost pair.
/// </remarks>
internal static class WordParagraphWriter
{
    /// <summary>
    /// Replaces the content of a paragraph with its new words.
    /// </summary>
    /// <param name="paragraph">The paragraph, as the reader read it from this document.</param>
    /// <param name="replacement">The new words with tags.</param>
    /// <param name="languageTag">The IETF tag of the language of the new words; empty to leave the languages as they are.</param>
    /// <returns>Whether the paragraph kept all of its inline structure and formatting.</returns>
    public static bool Write(WordParagraph paragraph, SegmentReplacement replacement, string languageTag)
    {
        var element = paragraph.Paragraph;
        foreach (var child in element.ChildElements.Where(child => child is not W.ParagraphProperties).ToList())
            child.Remove();

        foreach (var piece in paragraph.PiecesBefore)
            AppendPiece(element, piece, paragraph);

        var writtenAtoms = new HashSet<WordAtom>();
        bool keepsTags;
        if (TaggedText.TryRead(replacement.Text, out var taggedText, out _))
        {
            var tokenWriter = new TokenWriter(paragraph, languageTag, writtenAtoms);
            tokenWriter.Write(taggedText);
            keepsTags = taggedText.HasSameTagsAs(replacement.Source, out _) && tokenWriter.KeptAllContainers;
        }
        else
        {
            keepsTags = false;
            AppendWords(element, TaggedText.RemoveTags(replacement.Text), paragraph.TextFormatOf(0), languageTag, paragraph);
        }

        // What the model dropped follows its words, so that no picture or reference gets lost:
        foreach (var atom in paragraph.AtomsInOrder.Where(atom => !writtenAtoms.Contains(atom)))
        {
            foreach (var piece in atom.Pieces)
                AppendPiece(element, piece, paragraph);
        }

        foreach (var piece in paragraph.PiecesAfter)
            AppendPiece(element, piece, paragraph);

        return keepsTags && !paragraph.HasMixedFormatting;
    }

    /// <summary>
    /// Whether Word allows an element within another one.
    /// </summary>
    /// <remarks>
    /// The writer builds the pairs as the model nested them and puts the tags of their own where the model put them,
    /// which may be a place the source never had. Within an insertion or a move of the change tracking, Word allows
    /// runs and what lies between runs, but no link, simple field, custom XML, or subdocument; it would offer to
    /// repair the file. Everything else the writer creates may stand where the model put it.
    /// </remarks>
    /// <param name="parent">Where the element would go.</param>
    /// <param name="child">The element.</param>
    private static bool Allows(OpenXmlElement parent, OpenXmlElement child) =>
        parent is not (W.InsertedRun or W.MoveToRun) || child is not (W.Hyperlink or W.SimpleField or W.CustomXmlRun or W.SubDocumentReference);

    /// <summary>
    /// Writes the tokens of the new words into the paragraph, one after the other.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Only pairs whose both tags arrived go back; TaggedText.TryRead made sure that they nest. When the tags do not
    /// fit the source, the pairs follow the nesting of the model, so that a link keeps its words although the model
    /// dropped a tab. The writer keeps that valid for Word, see Allows:
    /// </para>
    /// <list type="bullet">
    /// <item>A tag of its own, e.g., a linked logo which the model moved into an insertion, goes right after the
    /// insertion, and the insertion goes on behind it. Nothing gets lost, so this counts as kept.</item>
    /// <item>A pair whose container may not stand within its outer pair, e.g., a link which the model put into an
    /// insertion, loses its container and keeps its words. This happens only when the tags do not fit anyway.</item>
    /// <item>A tag of its own which the model moved into the result of a field goes right behind the field, see
    /// FieldAround. Nothing gets lost, so this counts as kept.</item>
    /// </list>
    /// </remarks>
    private sealed class TokenWriter(WordParagraph paragraph, string languageTag, HashSet<WordAtom> writtenAtoms)
    {
        /// <summary>
        /// A pair whose opening tag was written and whose closing tag is still to come.
        /// </summary>
        /// <param name="id">The number of the pair.</param>
        /// <param name="outer">Where the content goes again once the pair closes, i.e., where its container stands.</param>
        /// <param name="container">The container the pair stands for; null when it has none, or when it lost it.</param>
        /// <param name="isField">Whether the pair encloses the result of a field, which Word replaces whenever it updates the field.</param>
        private sealed class OpenPair(int id, OpenXmlElement outer, OpenXmlElement? container, bool isField = false)
        {
            public int Id => id;

            public bool IsField => isField;

            /// <summary>
            /// The tags of their own which the model moved into the result of this field, which go right behind it, see FieldAround.
            /// </summary>
            public List<WordAtom> MovedBehind { get; } = [];

            /// <summary>
            /// Where the container stands; it moves when the container is opened again behind an element, see AppendWhereAllowed.
            /// </summary>
            public OpenXmlElement Outer { get; set; } = outer;

            public OpenXmlElement? Container => container;

            /// <summary>
            /// The copy of the container which was opened again behind an element which may not stand within it, and the
            /// element within the copy which holds the words; null as long as the first copy takes the words.
            /// </summary>
            public ContainerShell? Reopened { get; set; }
        }

        private readonly List<OpenPair> openPairs = [];
        private readonly Dictionary<int, HashSet<int>> sourcePairsAround = PairsAroundPlaceholders(paragraph.Segment.Source);
        private OpenXmlElement target = paragraph.Paragraph;

        /// <summary>
        /// Whether every pair whose both tags arrived kept its container.
        /// </summary>
        public bool KeptAllContainers { get; private set; } = true;

        public void Write(TaggedText taggedText)
        {
            var openIds = taggedText.Tokens.Where(token => token.Kind is TaggedTokenKind.OPEN).Select(token => token.Id).ToHashSet();
            var closeIds = taggedText.Tokens.Where(token => token.Kind is TaggedTokenKind.CLOSE).Select(token => token.Id).ToHashSet();
            foreach (var token in taggedText.Tokens)
            {
                switch (token.Kind)
                {
                    case TaggedTokenKind.TEXT:
                        AppendWords(this.target, token.Text, paragraph.TextFormatOf(this.openPairs.Count == 0 ? 0 : this.openPairs[^1].Id), languageTag, paragraph);
                        break;

                    case TaggedTokenKind.OPEN when closeIds.Contains(token.Id) && paragraph.Pairs.TryGetValue(token.Id, out var openedPair):
                        this.Open(token.Id, openedPair);
                        break;

                    case TaggedTokenKind.CLOSE when openIds.Contains(token.Id) && paragraph.Pairs.TryGetValue(token.Id, out var closedPair):
                        this.Close(closedPair);
                        break;

                    case TaggedTokenKind.PLACEHOLDER when paragraph.Placeholders.TryGetValue(token.Id, out var atom) && !writtenAtoms.Contains(atom):
                        if (this.FieldAround(token.Id) is { } field)
                            field.MovedBehind.Add(atom);
                        else
                            this.AppendAtom(atom);

                        break;
                }
            }
        }

        private void Open(int pairId, WordPair pair)
        {
            switch (pair)
            {
                case WordContainerPair { Container: var container } when Allows(this.target, container):
                    var (shell, content) = ShellOf(container);
                    this.target.AppendChild(shell);
                    this.openPairs.Add(new(pairId, this.target, container, container is W.SimpleField));
                    this.target = content;
                    break;

                // The words stay where they are, without the container:
                case WordContainerPair:
                    this.KeptAllContainers = false;
                    this.openPairs.Add(new(pairId, this.target, null));
                    break;

                // The start of a field or of a bookmark goes before the words, its end follows them:
                case WordBoundaryPair boundary:
                    this.openPairs.Add(new(pairId, this.target, null, boundary.IsField));
                    this.AppendAtom(boundary.Opening);
                    break;

                // The words within the pair take its formatting, see WordParagraph.TextFormatOf:
                default:
                    this.openPairs.Add(new(pairId, this.target, null));
                    break;
            }
        }

        private void Close(WordPair pair)
        {
            var openPair = this.openPairs[^1];
            this.openPairs.RemoveAt(this.openPairs.Count - 1);
            this.target = openPair.Outer;

            // The rest of an insertion behind a tag which moved out of it would be empty ballast, when nothing follows the tag:
            if (openPair.Reopened is (var shell, var content) && !content.HasChildren)
                shell.Remove();

            if (pair is WordBoundaryPair { Closing: var closing })
                this.AppendAtom(closing);

            foreach (var atom in openPair.MovedBehind)
                this.AppendAtom(atom);
        }

        /// <summary>
        /// Finds the outermost field into whose result the model moved a tag of its own, although the tag lay outside
        /// of it in the source.
        /// </summary>
        /// <remarks>
        /// Word replaces the result of a field whenever it updates the field, e.g., before printing, which would delete
        /// a reference to a footnote or a picture there. A tag which lay in the result in the source stays there.
        /// </remarks>
        /// <param name="placeholderId">The number of the tag.</param>
        /// <returns>The field, behind which the tag goes; null when the tag stays where the model put it.</returns>
        private OpenPair? FieldAround(int placeholderId)
        {
            var sourcePairs = this.sourcePairsAround.GetValueOrDefault(placeholderId);
            return this.openPairs.FirstOrDefault(openPair => openPair.IsField && sourcePairs?.Contains(openPair.Id) is not true);
        }

        private void AppendAtom(WordAtom atom)
        {
            writtenAtoms.Add(atom);
            foreach (var piece in atom.Pieces)
            {
                var element = piece.Element.Detached();
                if (piece.InRun)
                    this.target.AppendChild(RunOf(piece, element, paragraph));
                else
                    this.AppendWhereAllowed(element);
            }
        }

        /// <summary>
        /// Appends an element to the innermost container which allows it, and opens the containers it left again behind it.
        /// </summary>
        private void AppendWhereAllowed(OpenXmlElement element)
        {
            var level = this.openPairs.Count;
            var place = this.target;
            while (!Allows(place, element) && level > 0)
            {
                level--;
                place = this.openPairs[level].Outer;
            }

            place.AppendChild(element);
            for (; level < this.openPairs.Count; level++)
            {
                var openPair = this.openPairs[level];
                openPair.Outer = place;
                if (openPair.Container is null)
                    continue;

                var (shell, content) = ShellOf(openPair.Container);
                place.AppendChild(shell);

                // Word tells the changes of its change tracking apart by their numbers, so the second part of an insertion needs a number of its own:
                if (shell is W.RunTrackChangeType change)
                    change.Id = paragraph.NextAnnotationId();

                openPair.Reopened = new ContainerShell(shell, content);
                place = content;
            }

            this.target = place;
        }
    }

    /// <summary>
    /// Creates an empty copy of an element which encloses runs, with its attributes and properties.
    /// </summary>
    /// <returns>The copy, and the element within it which takes the runs.</returns>
    private static ContainerShell ShellOf(OpenXmlElement container)
    {
        var shell = container.CloneNode(false);
        switch (container)
        {
            case W.SdtRun contentControl:
                if (contentControl.SdtProperties is { } contentControlProperties)
                    shell.AppendChild(contentControlProperties.CloneNode(true));

                if (contentControl.SdtEndCharProperties is { } endProperties)
                    shell.AppendChild(endProperties.CloneNode(true));

                return new(shell, shell.AppendChild(new W.SdtContentRun()));

            case W.CustomXmlRun { CustomXmlProperties: { } customXmlProperties }:
                shell.AppendChild(customXmlProperties.CloneNode(true));
                break;

            case W.SimpleField { FieldData: { } fieldData }:
                shell.AppendChild(fieldData.CloneNode(true));
                break;
        }

        return new(shell, shell);
    }

    /// <summary>
    /// Moves an element of the paragraph into the new paragraph, with a run of its own when it sat in a run.
    /// </summary>
    private static void AppendPiece(OpenXmlElement target, WordPiece piece, WordParagraph paragraph)
    {
        var element = piece.Element.Detached();
        target.AppendChild(piece.InRun ? RunOf(piece, element, paragraph) : element);
    }

    /// <summary>
    /// Finds for every tag of its own the pairs it lies in.
    /// </summary>
    private static Dictionary<int, HashSet<int>> PairsAroundPlaceholders(TaggedText taggedText)
    {
        var pairsAround = new Dictionary<int, HashSet<int>>();
        var openPairs = new Stack<int>();
        foreach (var token in taggedText.Tokens)
        {
            switch (token.Kind)
            {
                case TaggedTokenKind.OPEN:
                    openPairs.Push(token.Id);
                    break;

                case TaggedTokenKind.CLOSE when openPairs.Count > 0:
                    openPairs.Pop();
                    break;

                case TaggedTokenKind.PLACEHOLDER:
                    pairsAround[token.Id] = [..openPairs];
                    break;
            }
        }

        return pairsAround;
    }

    /// <summary>
    /// Puts an element which belongs into a run, e.g., a tab or a picture, into a run of its own with its formatting.
    /// </summary>
    private static W.Run RunOf(WordPiece piece, OpenXmlElement element, WordParagraph paragraph)
    {
        var run = new W.Run();
        if (piece.RunProperties is { } format)
            run.AppendChild(CopyOf(format, paragraph));

        run.AppendChild(element);
        return run;
    }

    /// <summary>
    /// Copies the properties of a run for a new run.
    /// </summary>
    /// <remarks>
    /// A change of formatting which the change tracking recorded gets a number of its own in each copy, since Word
    /// tells these changes apart by their numbers, see WordAnnotationIds.
    /// </remarks>
    private static W.RunProperties CopyOf(W.RunProperties format, WordParagraph paragraph)
    {
        var copy = (W.RunProperties)format.CloneNode(true);
        if (copy.RunPropertiesChange is { } change)
            change.Id = paragraph.NextAnnotationId();

        return copy;
    }

    /// <summary>
    /// Appends words as a run, with tabs and line breaks as Word writes them.
    /// </summary>
    private static void AppendWords(OpenXmlElement target, string words, W.RunProperties? format, string languageTag, WordParagraph paragraph)
    {
        if (words.Length == 0)
            return;

        var run = new W.Run();
        if (format is not null)
            run.AppendChild(CopyOf(format, paragraph));

        var text = new StringBuilder();
        foreach (var character in words)
        {
            switch (character)
            {
                case '\t':
                    AppendText(run, text);
                    run.AppendChild(new W.TabChar());
                    break;

                case '\n':
                    AppendText(run, text);
                    run.AppendChild(new W.Break());
                    break;

                case '\r':
                    break;

                default:
                    text.Append(character);
                    break;
            }
        }

        AppendText(run, text);
        WordLanguage.Set(run, languageTag);
        target.AppendChild(run);
    }

    private static void AppendText(W.Run run, StringBuilder text)
    {
        if (text.Length == 0)
            return;

        run.AppendChild(new W.Text(OpenXmlText.XmlSafe(text.ToString())) { Space = SpaceProcessingModeValues.Preserve });
        text.Clear();
    }

    /// <summary>
    /// An empty copy of an element which encloses runs, see ShellOf.
    /// </summary>
    /// <param name="Shell">The copy, which goes into the paragraph.</param>
    /// <param name="Content">The element within the copy which takes the runs; the copy itself for most elements.</param>
    private readonly record struct ContainerShell(OpenXmlElement Shell, OpenXmlElement Content);
}