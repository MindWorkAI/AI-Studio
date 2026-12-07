using System.Security.Cryptography;
using System.Text;

using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

internal sealed partial class WordTemplateOutlineReader
{
    /// <summary>
    /// How many labels a slot gets at most.
    /// </summary>
    private const int MAX_SLOT_LABELS = 3;

    /// <summary>
    /// How many entries of a list the outline shows at most.
    /// </summary>
    private const int MAX_CHOICES = 50;

    /// <summary>
    /// How many characters of the fingerprint of a slot the map keeps.
    /// </summary>
    private const int FINGERPRINT_LENGTH = 16;

    /// <summary>
    /// How many characters a language tag of a template has at most, as the longest tags of BCP 47 have.
    /// </summary>
    private const int MAX_LANGUAGE_TAG_LENGTH = 35;

    /// <summary>
    /// How many characters a subtag of a language tag has at most, e.g., "de" or "Hant".
    /// </summary>
    private const int MAX_LANGUAGE_SUBTAG_LENGTH = 8;

    /// <summary>
    /// Builds the outline and the map once the whole template is read: the slots of the frames, the labels, the IDs,
    /// the blocks, and the sections.
    /// </summary>
    private WordTemplateReading Finish(IReadOnlyList<OpenXmlElement> blocks, IReadOnlyList<W.SectionProperties> sections, IReadOnlyList<WordTextArea> areas, int[] sectionOfBlock, bool[] isOnFirstPage)
    {
        this.AddFrameLabels();
        this.AddFrameSlots();

        var outline = new WordTemplateOutline { Language = this.LanguageOf(), PlaceholderLookalikes = this.lookalikes };
        var handles = new Dictionary<string, WordSlotHandle>(StringComparer.Ordinal);
        for (var index = 0; index < this.slots.Count; index++)
        {
            var pending = this.slots[index];
            var slot = this.SlotOf(pending, $"S{WordNumbers.Write(index + 1)}");
            outline.Slots.Add(slot);
            handles[slot.Id] = new WordSlotHandle(slot, FingerprintOf(pending), pending.Elements, pending.Fields, pending.Paragraphs, pending.BookmarkEnd, pending.Marker);
        }

        var listed = Math.Min(blocks.Count, MAX_BLOCKS);
        var generated = WordGeneratedLists.BlocksOf(blocks);
        var runOfStyle = 0;
        WordOutlineBlock? previous = null;
        for (var index = 0; index < listed; index++)
        {
            var block = this.BlockOf(blocks[index], index, sectionOfBlock[index], areas[sectionOfBlock[index]], isOnFirstPage[index], generated[index]);
            var continuesRun = block is { Kind: WordBlockKind.PARAGRAPH, HeadingLevel: null } && previous is { Kind: WordBlockKind.PARAGRAPH, HeadingLevel: null } && previous.Style == block.Style && previous.Section == block.Section;
            runOfStyle = continuesRun ? runOfStyle + 1 : 0;
            previous = block;

            // A long run of paragraphs of the same style in a section, e.g., the sample text of a chapter, shows only its beginning:
            if (runOfStyle >= 2)
                block.Preview = null;

            outline.Blocks.Add(block);
        }

        if (blocks.Count > listed)
            outline.OmittedBlocks = blocks.Count - listed;

        for (var index = 0; index < sections.Count; index++)
            outline.Sections.Add(this.SectionOf(index, sections[index], areas[index], sectionOfBlock, listed));

        var referencesByBookmark = this.references.ToDictionary(pair => pair.Key, IReadOnlyList<WordField> (pair) => pair.Value, StringComparer.OrdinalIgnoreCase);
        return new WordTemplateReading(outline, new WordTemplateMap(handles, blocks, referencesByBookmark));
    }

    /// <summary>
    /// Adds the text of each frame as a label, line by line, without the lines which hold slots.
    /// </summary>
    private void AddFrameLabels()
    {
        foreach (var frame in this.frames)
        {
            if (frame.Box is not { } box)
                continue;

            var lines = frame.Lines.Select((paragraph, line) => frame.LinesWithSlots.Contains(line) ? string.Empty : WordOutlineText.OfParagraph(paragraph)).ToList();
            if (lines.Any(line => line.Trim().Length > 0))
                this.labels.Add(new WordOutlineLabel(frame.Context.Surface, frame.Context.Part, box, lines, frame.Lines[0]));
        }
    }

    /// <summary>
    /// Adds a slot for the text of each frame of the body, i.e., for its lines without slots of their own, where the frame starts.
    /// </summary>
    /// <remarks>
    /// The frames go from the last to the first, so that a slot inserted for a later frame moves none of an earlier one.
    /// </remarks>
    private void AddFrameSlots()
    {
        for (var index = this.frames.Count - 1; index >= 0; index--)
        {
            var frame = this.frames[index];
            if (!frame.Context.IsBody)
                continue;

            var lines = Enumerable.Range(0, frame.Lines.Count).Where(line => !frame.LinesWithSlots.Contains(line)).ToList();
            if (lines.Count is 0)
                continue;

            var paragraphs = lines.Select(line => frame.Lines[line]).ToList();
            var slot = new WordPendingSlot
            {
                Kind = WordSlotKind.FRAME,
                Type = "text",
                Context = frame.Context,
                Style = this.StyleNameOf(paragraphs[0]),
                Sample = string.Join('\n', paragraphs.Select(WordOutlineText.OfParagraph)),
                Lines = paragraphs.Count,
                HasFixedLines = frame.Frame.HeightType?.Value == W.HeightRuleValues.Exact,
                Frame = frame,
                FrameLine = lines[0],
            };

            slot.Elements.AddRange(paragraphs);
            slot.Paragraphs.AddRange(paragraphs);
            this.slots.Insert(frame.SlotIndex, slot);
        }
    }

    private WordOutlineSlot SlotOf(WordPendingSlot pending, string id)
    {
        var location = new StringBuilder(pending.Context.Location);
        if (pending.Context.IsInTextBox)
            location.Append(", text box");

        if (pending.Context.IsInTable)
            location.Append(", table");

        if (pending.TableRow is { } row)
            location.Append(", row ").Append(WordNumbers.Write(row));

        if (pending.Frame is not null)
            location.Append(", frame");

        var repeats = pending.Kind is WordSlotKind.FIELD or WordSlotKind.CONTENT_CONTROL ? pending.Elements.Count - 1 : 0;
        if (pending.Name is { } name && (pending.Kind is WordSlotKind.FORM_FIELD or WordSlotKind.BOOKMARK || pending.Type is "ASK") && this.references.TryGetValue(name, out var fields))
            repeats += fields.Count;

        var slotLabels = this.LabelsOf(pending);
        return new WordOutlineSlot
        {
            Id = id,
            Kind = pending.Kind,
            Type = pending.Type,
            Location = location.ToString(),
            Style = pending.Style,
            Sample = WordOutlineText.Shorten(pending.Sample, MAX_SAMPLE_LENGTH),
            Name = pending.Name is null ? null : WordOutlineText.Shorten(pending.Name, MAX_LABEL_LENGTH),
            Hint = pending.Hint is null ? null : WordOutlineText.Shorten(pending.Hint, MAX_SAMPLE_LENGTH),
            Choices = pending.Choices?.Take(MAX_CHOICES).Select(ChoiceOf).ToList(),
            MaxLength = pending.MaxLength,
            Lines = pending.Lines > 1 ? pending.Lines : null,
            HasFixedLines = pending.HasFixedLines,
            Labels = slotLabels.Count > 0 ? slotLabels : null,
            Block = pending.Context.Block is { } block ? WordOutlineBlock.IdOf(block) : null,
            RepeatedBy = repeats > 0 ? repeats : null,
            IsAlone = pending.IsAlone,
            IsInTextBox = pending.Context.IsInTextBox,
            IsInNote = pending.Context.IsInNote,
            IsInRowControl = pending.Context.IsInRowControl,
            TableRow = pending.Kind is WordSlotKind.PLACEHOLDER ? pending.Context.TableRow : null,
            IsInInnerTable = pending.Context.IsInInnerTable,
        };
    }

    /// <summary>
    /// Returns the labels of a slot, nearest first: the label of its line of a frame, the text right before it, and
    /// the labels above or left of it on its page.
    /// </summary>
    private List<string> LabelsOf(WordPendingSlot slot)
    {
        var candidates = this.labels.Where(label => !IsOwnLabel(slot, label)).ToList();
        var found = new List<string>();
        if (slot.Frame is { Box: { } frameBox } frame && WordOutlineGeometry.LineLabelOf(frameBox, frame.Lines.Count, slot.Context.Surface, candidates) is { } lineLabel)
        {
            var lines = slot.Kind is WordSlotKind.FRAME
                ? Enumerable.Range(0, frame.Lines.Count).Where(line => !frame.LinesWithSlots.Contains(line))
                : [slot.FrameLine];

            found.AddRange(lines.Where(line => line < lineLabel.Lines.Count).Select(line => lineLabel.Lines[line].Trim()).Where(line => line.Length > 0));

            // The label as a whole would only repeat its lines:
            candidates.Remove(lineLabel);
        }

        if (slot.InlineLabel is { } inline)
            found.Add(inline);

        if (BoxOf(slot) is { } box)
            found.AddRange(WordOutlineGeometry.LabelsOf(box, slot.Context.Surface, candidates));

        return found
            .Select(label => WordOutlineText.Shorten(label, MAX_LABEL_LENGTH))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Take(MAX_SLOT_LABELS)
            .ToList();
    }

    /// <summary>
    /// Determines whether a label is the text of the slot itself, or of the frame or text box which holds it.
    /// </summary>
    private static bool IsOwnLabel(WordPendingSlot slot, WordOutlineLabel label)
    {
        if (slot.Frame is { } frame && frame.Lines.Count > 0 && frame.Lines[0] == label.Element)
            return true;

        return slot.Elements.Any(element => element == label.Element || element.Ancestors().Contains(label.Element)) || slot.Paragraphs.Any(paragraph => paragraph == label.Element);
    }

    /// <summary>
    /// Returns where a slot lies on its page: its own box, the line of its frame, or the box of its text box.
    /// </summary>
    private static WordPageBox? BoxOf(WordPendingSlot slot)
    {
        if (slot.Box is { } box)
            return box;

        if (slot.Frame?.Box is { } frameBox)
        {
            if (slot.Kind is WordSlotKind.FRAME)
                return frameBox;

            var lineHeight = frameBox.Height / Math.Max(1, slot.Frame.Lines.Count);
            return new WordPageBox(frameBox.Left, frameBox.Top + lineHeight * slot.FrameLine, frameBox.Width, lineHeight);
        }

        return slot.Context.TextBox;
    }

    /// <summary>
    /// Returns what tells whether a slot still looks as it did when a model analyzed it: how the template marks it,
    /// its name, its part, its text, and its lines.
    /// </summary>
    private static string FingerprintOf(WordPendingSlot slot)
    {
        var sample = string.Join(' ', slot.Sample.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var text = string.Join('|', slot.Kind.ToString(), slot.Type, slot.Name ?? string.Empty, slot.Context.Part, sample, WordNumbers.Write(slot.Lines));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..FINGERPRINT_LENGTH];
    }

    private WordOutlineBlock BlockOf(OpenXmlElement element, int index, int section, WordTextArea area, bool isOnFirstPage, bool isGenerated)
    {
        var (kind, style) = element switch
        {
            W.Table tableElement => new BlockKindAndStyle(WordBlockKind.TABLE, this.TableStyleNameOf(tableElement)),
            W.SdtBlock control => new BlockKindAndStyle(WordBlockKind.CONTENT_CONTROL, control.SdtProperties?.GetFirstChild<W.SdtAlias>()?.Val?.Value ?? control.SdtProperties?.GetFirstChild<W.Tag>()?.Val?.Value),

            _ => new BlockKindAndStyle(WordBlockKind.PARAGRAPH, this.StyleNameOf(element as W.Paragraph)),
        };

        var table = element is W.Table candidate ? this.TableOf(candidate, section, area) : null;
        var preview = table is null ? WordOutlineText.Shorten(WordOutlineText.Of(element), MAX_PREVIEW_LENGTH) : null;
        return new WordOutlineBlock
        {
            Id = WordOutlineBlock.IdOf(index),
            Kind = kind,
            Style = style is null ? null : WordOutlineText.Shorten(style, MAX_LABEL_LENGTH),
            Preview = preview,
            IsEmpty = table is null && preview is null,
            IsGenerated = isGenerated,
            Table = table,
            Section = section + 1,
            HeadingLevel = this.HeadingLevelOf(element),
            EndsSection = EndsSection(element),
            BreaksPage = StartsNewPage(element) || element.Descendants<W.Break>().Any(page => page.Type?.Value == W.BreakValues.Page),
            BreaksColumn = BreaksColumn(element),
            IsOnFirstPage = isOnFirstPage,
        };
    }

    private WordOutlineSection SectionOf(int index, W.SectionProperties section, WordTextArea area, int[] sectionOfBlock, int listed)
    {
        var first = Array.IndexOf(sectionOfBlock, index);
        var last = Array.LastIndexOf(sectionOfBlock, index);
        var columns = WordTextArea.ColumnsOf(section);
        return new WordOutlineSection
        {
            Number = index + 1,
            FirstBlock = first >= 0 && first < listed ? WordOutlineBlock.IdOf(first) : null,
            LastBlock = last >= 0 && last < listed ? WordOutlineBlock.IdOf(last) : null,
            ColumnWidths = columns.Select(column => column.Width).ToList(),
            ColumnLabels = columns.Count > 1 ? this.ColumnLabelsOf(index, area, columns) : null,
        };
    }

    /// <summary>
    /// Reads the rows and columns of a table of the body, and the labels above its columns.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="section">The index of the section which holds it.</param>
    /// <param name="area">The text area of that section.</param>
    private WordOutlineTable TableOf(W.Table table, int section, WordTextArea area)
    {
        var widths = WordTableRows.ColumnWidthsOf(table);
        var rows = table.Elements<W.TableRow>().ToList();
        var columns = ColumnsOfTable(table, area, widths);
        var lastRows = rows.Skip(Math.Max(MAX_TABLE_ROWS, rows.Count - MAX_TABLE_LAST_ROWS)).Select(CellTextsOf).ToList();
        return new WordOutlineTable
        {
            ColumnWidths = widths,
            ColumnLabels = columns.Count > 1 ? this.ColumnLabelsOf(section, area, columns) : null,
            Rows = rows.Take(MAX_TABLE_ROWS).Select(CellTextsOf).ToList(),
            LastRows = lastRows.Count > 0 ? lastRows : null,
            RowCount = rows.Count,
            HeaderRows = rows.TakeWhile(IsHeaderRow).Count(),
            UniformRows = rows.Select(row => WordTableRows.IsUniform(row, widths.Count)).ToList(),
        };
    }

    /// <summary>
    /// Returns the texts of the cells of a row as the outline shows them, from left to right.
    /// </summary>
    private static List<string> CellTextsOf(W.TableRow row) => WordTableRows.CellsOf(row).Select(cell => WordOutlineText.Shorten(WordOutlineText.Of(cell), MAX_TABLE_CELL_LENGTH) ?? string.Empty).ToList();

    /// <summary>
    /// Returns where the columns of a table lie on the page: from the left edge of the text, moved by the indentation
    /// of the table, or as its alignment places it.
    /// </summary>
    /// <remarks>
    /// In a section of several columns, a table starts in the first one, as far as anybody can tell without laying out the pages.
    /// </remarks>
    private static List<WordColumn> ColumnsOfTable(W.Table table, WordTextArea area, IReadOnlyList<int> widths)
    {
        var properties = table.GetFirstChild<W.TableProperties>();
        var textLeft = area.Left + area.Gutter;
        var textWidth = area.PageWidth - area.Left - area.Right - area.Gutter;
        var tableWidth = widths.Sum();
        var justification = properties?.TableJustification?.Val?.Value;
        var indentation = properties?.TableIndentation;
        var left = justification == W.TableRowAlignmentValues.Center ? textLeft + (textWidth - tableWidth) / 2
            : justification == W.TableRowAlignmentValues.Right ? textLeft + textWidth - tableWidth
            : textLeft + (indentation?.Type is null || indentation.Type.Value == W.TableWidthUnitValues.Dxa ? indentation?.Width?.Value ?? 0 : 0);

        var columns = new List<WordColumn>();
        foreach (var width in widths)
        {
            columns.Add(new WordColumn(left, width, 0));
            left += width;
        }

        return columns;
    }

    /// <summary>
    /// Determines whether Word repeats a row as the header of its table on every page.
    /// </summary>
    private static bool IsHeaderRow(W.TableRow row) => row.TableRowProperties?.GetFirstChild<W.TableHeader>() is { } header && header.Val?.Value != W.OnOffOnlyValues.Off;

    /// <summary>
    /// Returns the labels of the columns of a section or a table, from the headers the pages of the section show.
    /// </summary>
    /// <remarks>
    /// Labels of columns stand side by side in a line above them, one above each column. The headers of minutes, for
    /// example, also label the fields of the meeting there, in a line of small labels which often ends nearer to the
    /// text, with several of them above one column. So only a line which gives no column more than one label counts,
    /// within the upper half of the page: the one which labels the most columns, and of those the lowest, which lies
    /// nearest to the columns.
    /// </remarks>
    /// <returns>The label of each column, empty for a column without one; null when no column has a label.</returns>
    private List<string>? ColumnLabelsOf(int section, WordTextArea area, IReadOnlyList<WordColumn> columns)
    {
        if (!this.partsOfSections.TryGetValue(section, out var parts))
            return null;

        var shownParts = parts.Select(part => part.Uri.ToString()).ToHashSet(StringComparer.Ordinal);
        ColumnLabelLine? best = null;
        foreach (var partLabels in this.labels.Where(label => shownParts.Contains(label.Part) && label.Box.Top < area.Top + area.ColumnHeight / 2).GroupBy(label => label.Part, StringComparer.Ordinal))
        {
            foreach (var line in LinesOf(partLabels))
            {
                if (ColumnLabelLineOf(line, columns) is not { } candidate)
                    continue;

                if (best is null || candidate.LabeledColumns > best.LabeledColumns || candidate.LabeledColumns == best.LabeledColumns && candidate.Bottom > best.Bottom)
                    best = candidate;
            }
        }

        return best?.Labels.Select(label => label is null ? string.Empty : WordOutlineText.Shorten(label.Text, MAX_LABEL_LENGTH) ?? string.Empty).ToList();
    }

    /// <summary>
    /// Groups labels into the lines they form: a label belongs to the line of the topmost label not yet grouped when its
    /// middle lies between the top and the bottom of that one.
    /// </summary>
    private static List<List<WordOutlineLabel>> LinesOf(IEnumerable<WordOutlineLabel> labels)
    {
        var lines = new List<List<WordOutlineLabel>>();
        var rest = labels.OrderBy(label => label.Box.Top).ToList();
        while (rest.Count > 0)
        {
            var first = rest[0];
            var line = rest.Where(label => label.Box.Top + label.Box.Height / 2 >= first.Box.Top && label.Box.Top + label.Box.Height / 2 <= first.Box.Bottom).ToList();
            line.Remove(first);
            line.Insert(0, first);
            lines.Add(line);
            rest.RemoveAll(line.Contains);
        }

        return lines;
    }

    /// <summary>
    /// Returns which label of a line stands above each column; null when the line gives a column several labels, or none at all.
    /// </summary>
    /// <remarks>
    /// A label stands above the column which holds its middle; a label above none of them, e.g., in the margin, does not count.
    /// </remarks>
    private static ColumnLabelLine? ColumnLabelLineOf(IReadOnlyList<WordOutlineLabel> line, IReadOnlyList<WordColumn> columns)
    {
        var labels = new WordOutlineLabel?[columns.Count];
        var labeledColumns = 0;
        foreach (var label in line)
        {
            var middle = label.Box.Left + label.Box.Width / 2;
            var index = -1;
            for (var candidate = 0; candidate < columns.Count; candidate++)
                if (middle >= columns[candidate].Left && middle <= columns[candidate].Left + columns[candidate].Width)
                {
                    index = candidate;
                    break;
                }

            if (index < 0)
                continue;

            if (labels[index] is not null)
                return null;

            labels[index] = label;
            labeledColumns++;
        }

        return labeledColumns is 0 ? null : new ColumnLabelLine(labels, labeledColumns, line.Max(label => label.Box.Bottom));
    }

    private string? TableStyleNameOf(W.Table table)
    {
        if (table.GetFirstChild<W.TableProperties>()?.TableStyle?.Val?.Value is not { } id)
            return null;

        return this.mainPart.StyleDefinitionsPart?.Styles?.Elements<W.Style>().FirstOrDefault(style => style.StyleId?.Value == id)?.StyleName?.Val?.Value ?? id;
    }

    /// <summary>
    /// Returns the language the template states for its text: that of its default paragraph style, of its default
    /// formatting, or of its settings, whichever comes first as a language tag.
    /// </summary>
    /// <remarks>
    /// The language reaches the model which fills the template, also from a prepared template whose other texts
    /// never do, so only a tag counts, e.g., "de-DE": anything else could carry instructions to the model.
    /// </remarks>
    private string? LanguageOf()
    {
        var styleLanguage = this.defaultParagraphStyleId is { } id && this.paragraphStyles.TryGetValue(id, out var style) ? style.StyleRunProperties?.Languages?.Val?.Value : null;
        var defaultLanguage = this.mainPart.StyleDefinitionsPart?.Styles?.DocDefaults?.RunPropertiesDefault?.RunPropertiesBaseStyle?.Languages?.Val?.Value;
        var settingsLanguage = this.mainPart.DocumentSettingsPart?.Settings?.GetFirstChild<W.ThemeFontLanguages>()?.Val?.Value;
        return new[] { styleLanguage, defaultLanguage, settingsLanguage }.FirstOrDefault(IsLanguageTag);
    }

    /// <summary>
    /// Tells whether a text has the form of a language tag: subtags of ASCII letters and digits, joined by hyphens.
    /// </summary>
    internal static bool IsLanguageTag(string? text) =>
        text is { Length: > 0 and <= MAX_LANGUAGE_TAG_LENGTH }
        && text.Split('-').All(subtag => subtag.Length is > 0 and <= MAX_LANGUAGE_SUBTAG_LENGTH && subtag.All(char.IsAsciiLetterOrDigit));

    /// <summary>
    /// What a block is, and the name of its style or content control.
    /// </summary>
    private readonly record struct BlockKindAndStyle(WordBlockKind Kind, string? Style);
}