using AIStudio.Tools.TemplatePlaceholders;

using DocumentFormat.OpenXml;

using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using W = DocumentFormat.OpenXml.Wordprocessing;
using W14 = DocumentFormat.OpenXml.Office2010.Word;
using W15 = DocumentFormat.OpenXml.Office2013.Word;

namespace AIStudio.Tools.Word;

internal sealed partial class WordTemplateOutlineReader
{
    /// <summary>
    /// The kinds of fields which repeat the value of a slot elsewhere or look it up, rather than take one themselves.
    /// </summary>
    private static readonly HashSet<string> FIELDS_WITHOUT_SLOTS = new(StringComparer.Ordinal)
    {
        "PAGE", "NUMPAGES", "SECTIONPAGES", "SECTION", "PAGEREF", "NOTEREF", "SEQ", "TOC", "TOA", "INDEX", "HYPERLINK",
        "INCLUDEPICTURE", "INCLUDETEXT", "LINK", "EMBED", "IF", "STYLEREF", "FILENAME", "FILESIZE", "NUMWORDS", "NUMCHARS",
        "CREATEDATE", "SAVEDATE", "PRINTDATE", "EDITTIME", "REVNUM", "AUTHOR", "LASTSAVEDBY", "TEMPLATE", "USERNAME",
        "USERINITIALS", "USERADDRESS", "SYMBOL", "EQ", "QUOTE", "GOTOBUTTON", "MACROBUTTON", "LISTNUM", "AUTONUM",
        "AUTONUMLGL", "AUTONUMOUT", "BARCODE", "DISPLAYBARCODE", "BIBLIOGRAPHY", "CITATION", "TC", "XE", "RD", "TA",
        "PRIVATE", "ADVANCE", "SET", "SKIPIF", "NEXT", "NEXTIF", "MERGEREC", "MERGESEQ", "COMPARE", "DATABASE",
    };

    /// <summary>
    /// The kinds of fields whose result an export sets; the kind is the type of their slot.
    /// </summary>
    private static readonly HashSet<string> FIELDS_WITH_SLOTS = new(StringComparer.Ordinal)
    {
        "DOCPROPERTY", "DOCVARIABLE", "MERGEFIELD", "DATE", "TIME", "FILLIN", "ASK",
    };

    private readonly Dictionary<string, WordPendingSlot> groups = new(StringComparer.Ordinal);

    /// <summary>
    /// How many occurrences of slots the reader found so far, those which joined the slot of their group included.
    /// </summary>
    private int occurrences;

    /// <summary>
    /// Visits a block of the body or of a container, e.g., of a cell or a header.
    /// </summary>
    private void VisitBlock(OpenXmlElement block, WordOutlineContext context)
    {
        switch (block)
        {
            case W.Paragraph paragraph:
                this.VisitParagraph(paragraph, context);
                break;

            case W.Table table:
                this.currentFrame = null;
                this.VisitTable(table, context);
                break;

            case W.SdtBlock control:
                this.currentFrame = null;
                this.VisitContentControl(control, null, context);
                break;

            case W.CustomXmlBlock:
                this.VisitContainer(block, context);
                break;
        }
    }

    /// <summary>
    /// Visits the blocks of a container, e.g., of a header, a cell, or the content of a content control.
    /// </summary>
    private void VisitContainer(OpenXmlElement container, WordOutlineContext context)
    {
        foreach (var child in container.ChildElements)
            this.VisitBlock(child, context);
    }

    private void VisitParagraph(W.Paragraph paragraph, WordOutlineContext context)
    {
        var frame = !context.IsInTable && !context.IsInTextBox ? this.FrameOf(paragraph) : null;
        if (frame is null)
            this.currentFrame = null;
        else if (this.currentFrame is null || !this.currentFrame.Takes(frame) || this.currentFrame.Context.Part != context.Part)
        {
            this.currentFrame = new WordFrameGroup(frame, context, this.slots.Count);
            this.frames.Add(this.currentFrame);
        }

        var slotsBefore = this.slots.Count;
        var occurrencesBefore = this.occurrences;

        foreach (var control in OutermostOf<W.SdtRun>(paragraph))
            this.VisitContentControl(control, paragraph, context);

        foreach (var field in WordFields.Of(paragraph))
            this.VisitField(field, context);

        this.VisitBookmarks(paragraph, context);
        this.VisitTextBoxes(paragraph, context);
        this.VisitPlaceholders(paragraph, context);

        var hasSlots = this.occurrences > occurrencesBefore;
        if (this.currentFrame is not null)
        {
            var line = this.currentFrame.Lines.Count;
            this.currentFrame.Lines.Add(paragraph);
            if (hasSlots)
                this.currentFrame.LinesWithSlots.Add(line);

            for (var index = slotsBefore; index < this.slots.Count; index++)
            {
                this.slots[index].Frame = this.currentFrame;
                this.slots[index].FrameLine = line;
            }

            return;
        }

        if (!hasSlots)
            this.VisitParagraphSlot(paragraph, context);
    }

    /// <summary>
    /// Takes each placeholder of AI Studio in a paragraph as a slot, e.g., <c>{{meeting.date}}</c>, see PlaceholderCatalog.
    /// </summary>
    /// <remarks>
    /// A placeholder counts where the plain text of the runs of the paragraph holds it, also across several runs,
    /// which the spell checker of Word often makes. One which only the visible text shows, e.g., across a link or within
    /// the result of a field, becomes a slot of the type "unsupported", so that a check of the template can report it.
    /// The type of any other slot is the kind of its placeholder, or "unknown" for a name the catalog does not know. A
    /// text which only looks like a placeholder, e.g., <c>{{meeting_date}}</c>, becomes no slot, see
    /// WordTemplateOutline.PlaceholderLookalikes.
    /// </remarks>
    private void VisitPlaceholders(W.Paragraph paragraph, WordOutlineContext context)
    {
        var visibleText = WordOutlineText.OfParagraph(paragraph);
        if (!visibleText.Contains("{{", StringComparison.Ordinal))
            return;

        foreach (var lookalike in PlaceholderMarkers.FindLookalikes(visibleText))
            this.lookalikes.Add(new PlaceholderIssue(PlaceholderIssueKind.LOOKS_LIKE_A_PLACEHOLDER, lookalike, PlaceOf(context), context.TableRow));

        var visible = PlaceholderMarkers.Find(visibleText);
        if (visible.Count is 0)
            return;

        var runText = WordRunText.Of(paragraph).Text;
        var markers = PlaceholderMarkers.Find(runText);
        var style = this.StyleNameOf(paragraph);
        foreach (var marker in markers)
        {
            var markerText = runText.Substring(marker.Start, marker.Length);
            var slot = this.Add(new WordPendingSlot
            {
                Kind = WordSlotKind.PLACEHOLDER,
                Type = marker.Placeholder is { } placeholder ? placeholder.Kind.ToString().ToLowerInvariant() : PLACEHOLDER_TYPE_UNKNOWN,
                Context = context,
                Style = style,
                Sample = markerText,
                Name = marker.Placeholder?.Name ?? marker.Name,
                TableRow = context.TableRow,
                Marker = marker,
                IsAlone = visibleText.Trim() == markerText,
            });

            slot.Elements.Add(paragraph);
        }

        // Placeholders which the runs do not hold as plain text:
        var found = markers.Select(marker => marker.Name).ToList();
        foreach (var marker in visible)
        {
            if (found.Remove(marker.Name))
                continue;

            var slot = this.Add(new WordPendingSlot
            {
                Kind = WordSlotKind.PLACEHOLDER,
                Type = PLACEHOLDER_TYPE_UNSUPPORTED,
                Context = context,
                Style = style,
                Sample = visibleText.Substring(marker.Start, marker.Length),
                Name = marker.Placeholder?.Name ?? marker.Name,
                TableRow = context.TableRow,
            });

            slot.Elements.Add(paragraph);
        }
    }

    /// <summary>
    /// Where a check of the template says a text lies, as WordPlaceholderLayout says it of a slot.
    /// </summary>
    private static PlaceholderPlace PlaceOf(WordOutlineContext context)
    {
        if (context.IsInNote)
            return PlaceholderPlace.NOTE;

        if (context.IsInRowControl)
            return PlaceholderPlace.CONTENT_CONTROL_ROW;

        if (context.TableRow is not null)
            return PlaceholderPlace.TABLE_ROW;

        if (context.IsInTextBox)
            return PlaceholderPlace.TEXT_BOX;

        return context.IsBody ? PlaceholderPlace.BODY : PlaceholderPlace.HEADER_OR_FOOTER;
    }

    /// <summary>
    /// Takes a short paragraph before the first heading in a style of its own as a slot, e.g., the subject line of a letter.
    /// </summary>
    /// <remarks>
    /// Only a style which the template defines itself, or the built-in title and subtitle, tells such a paragraph
    /// from the sample text around it.
    /// </remarks>
    private void VisitParagraphSlot(W.Paragraph paragraph, WordOutlineContext context)
    {
        if (!context.IsBody || context.IsInTable || context.IsInTextBox || !context.IsBeforeFirstHeading || this.coveredParagraphs.Contains(paragraph))
            return;

        var styleId = paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value;
        if (styleId is null || styleId == this.defaultParagraphStyleId || !this.paragraphStyles.TryGetValue(styleId, out var style))
            return;

        var name = style.StyleName?.Val?.Value ?? styleId;
        var isTitle = name.Equals("Title", StringComparison.OrdinalIgnoreCase) || name.Equals("Subtitle", StringComparison.OrdinalIgnoreCase);
        if (style.CustomStyle?.Value is not true && !isTitle)
            return;

        var text = WordOutlineText.OfParagraph(paragraph).Trim();
        if (text.Length is 0 or > MAX_PARAGRAPH_SLOT_LENGTH)
            return;

        var slot = this.Add(new WordPendingSlot { Kind = WordSlotKind.PARAGRAPH, Type = "text", Context = context, Style = name, Sample = text, InlineLabel = this.PreviousParagraphLabelOf(paragraph) });
        slot.Elements.Add(paragraph);
        slot.Paragraphs.Add(paragraph);
    }

    private void VisitTable(W.Table table, WordOutlineContext context)
    {
        var inTable = context with { IsInTable = true, IsInInnerTable = context.IsInTable };
        var columns = table.GetFirstChild<W.TableGrid>()?.Elements<W.GridColumn>().Count() ?? 0;
        var takesCells = columns is > 1 and <= MAX_FORM_TABLE_COLUMNS && (!context.IsBody || context.IsBeforeFirstHeading);
        var rowNumber = 0;
        foreach (var element in table.ChildElements)
        {
            if (element is W.SdtRow rowControl)
            {
                this.VisitRowControl(rowControl, inTable);
                continue;
            }

            if (element is not W.TableRow row)
                continue;

            rowNumber++;
            // A table within a row repeats with it, so what it holds counts toward that row:
            inTable = inTable with { TableRow = context.IsBody && !context.IsInTable && table == context.RowTable ? rowNumber : context.TableRow };
            string? label = null;
            foreach (var child in row.ChildElements)
            {
                if (child is W.SdtCell control)
                {
                    this.VisitContentControl(control, null, inTable);
                    label = null;
                    continue;
                }

                if (child is not W.TableCell cell)
                    continue;

                var occurrencesBefore = this.occurrences;
                this.VisitContainer(cell, inTable);
                this.currentFrame = null;

                var hasSlots = this.occurrences > occurrencesBefore;
                var text = WordOutlineText.Of(cell).Trim();
                if (takesCells && label is not null && !hasSlots && !IsMergedIntoCellAbove(cell) && text.Length <= MAX_PARAGRAPH_SLOT_LENGTH && cell.Elements<W.Table>().FirstOrDefault() is null)
                {
                    var slot = this.Add(new WordPendingSlot { Kind = WordSlotKind.TABLE_CELL, Type = "text", Context = inTable, Style = this.StyleNameOf(cell.GetFirstChild<W.Paragraph>()), Sample = text, InlineLabel = label, TableRow = rowNumber });
                    slot.Elements.Add(cell);
                    slot.Paragraphs.AddRange(cell.Elements<W.Paragraph>());
                    label = null;
                    continue;
                }

                label = !hasSlots && text.Length is > 0 and <= MAX_CELL_LABEL_LENGTH && !text.Contains('\n') ? text : null;
            }
        }
    }

    private static bool IsMergedIntoCellAbove(W.TableCell cell) => cell.TableCellProperties?.VerticalMerge is { } merge && merge.Val?.Value != W.MergedCellValues.Restart;

    /// <summary>
    /// Visits the rows of a table within a content control, e.g., one of Word's repeating sections, for the placeholders
    /// of AI Studio only.
    /// </summary>
    /// <remarks>
    /// AI Studio repeats rows of its own, see WordPlaceholderLayout, and leaves such rows as they are. Their placeholders
    /// become slots only so that a check of the template can report them, and the rows count no more among the rows of
    /// their table than before.
    /// </remarks>
    private void VisitRowControl(W.SdtRow control, WordOutlineContext context)
    {
        var inControl = context with { TableRow = null, IsInRowControl = true };
        foreach (var paragraph in control.Descendants<W.Paragraph>())
            this.VisitPlaceholders(paragraph, inControl);
    }

    /// <summary>
    /// Visits a content control: one which takes a value becomes a slot; the content of any other is visited, also of
    /// one around a placeholder of AI Studio, e.g., <c>{{content}}</c> in a control of rich text.
    /// </summary>
    /// <param name="control">The content control at the level of a block, a run, or a cell.</param>
    /// <param name="paragraph">The paragraph which holds a content control at the level of a run; null for any other.</param>
    /// <param name="context">Where the control is.</param>
    private void VisitContentControl(OpenXmlElement control, W.Paragraph? paragraph, WordOutlineContext context)
    {
        var properties = control.GetFirstChild<W.SdtProperties>();
        if (properties?.GetFirstChild<W.SdtContentPicture>() is not null || properties?.GetFirstChild<W.SdtContentEquation>() is not null || properties?.GetFirstChild<W.SdtContentCitation>() is not null || properties?.GetFirstChild<W.SdtContentBibliography>() is not null)
            return;

        var content = control.ChildElements.FirstOrDefault(child => child is W.SdtContentBlock or W.SdtContentRun or W.SdtContentCell);
        var isContainer = properties?.GetFirstChild<W.SdtContentDocPartObject>() is not null || properties?.GetFirstChild<W.SdtContentGroup>() is not null || properties?.GetFirstChild<W15.SdtRepeatedSection>() is not null || properties?.GetFirstChild<W15.SdtRepeatedSectionItem>() is not null;
        // A control around a placeholder of AI Studio is no slot, as a bookmark or a cell around one is none, unless Word
        // fills it from a store anyway:
        var holdsPlaceholders = content is not null && properties?.GetFirstChild<W.DataBinding>() is null && PlaceholderMarkers.HasAny(WordOutlineText.Of(content));
        if (isContainer || holdsPlaceholders)
        {
            this.VisitContentOf(content, paragraph, context);
            return;
        }

        var name = properties?.GetFirstChild<W.SdtAlias>()?.Val?.Value ?? properties?.GetFirstChild<W.Tag>()?.Val?.Value;
        var hints = new List<string>();
        string type;
        List<string>? choices = null;
        var sample = content is null ? string.Empty : WordOutlineText.Of(content);
        if (properties?.GetFirstChild<W.SdtContentText>() is { } plainText)
            type = plainText.MultiLine?.Value is true ? "text of several lines" : "text";
        else if (properties?.GetFirstChild<W.SdtContentDate>() is { } date)
        {
            type = "date";
            if (date.DateFormat?.Val?.Value is { Length: > 0 } format)
                hints.Add($"format {format}");
        }
        else if (properties?.GetFirstChild<W.SdtContentDropDownList>() is { } dropDown)
        {
            type = "dropdown";
            choices = ChoicesOf(dropDown.Elements<W.ListItem>());
        }
        else if (properties?.GetFirstChild<W.SdtContentComboBox>() is { } comboBox)
        {
            type = "combo box";
            choices = ChoicesOf(comboBox.Elements<W.ListItem>());
        }
        else if (properties?.GetFirstChild<W14.SdtContentCheckBox>() is { } checkBox)
        {
            type = "checkbox";
            sample = checkBox.Checked?.Val?.Value == W14.OnOffValues.One || checkBox.Checked?.Val?.Value == W14.OnOffValues.True ? "checked" : "unchecked";
        }
        else
            type = control is W.SdtBlock or W.SdtCell ? "rich text of several paragraphs" : "rich text";

        if (properties?.GetFirstChild<W.ShowingPlaceholder>().IsOn is true)
            hints.Add("shows its placeholder text");

        var groupKey = properties?.GetFirstChild<W.DataBinding>() is { XPath.Value: { Length: > 0 } path } binding
            ? $"binding|{binding.StoreItemId?.Value}|{path}"
            : null;

        var slot = this.Add(new WordPendingSlot
        {
            Kind = WordSlotKind.CONTENT_CONTROL,
            Type = type,
            Context = context,
            Style = this.StyleNameOf(paragraph ?? control.Descendants<W.Paragraph>().FirstOrDefault()),
            Sample = sample,
            Name = name,
            Hint = hints.Count > 0 ? string.Join("; ", hints) : null,
            Choices = choices,
            Lines = control is W.SdtBlock ? Math.Max(1, control.Descendants<W.Paragraph>().Count()) : 1,
            InlineLabel = paragraph is null ? null : this.InlineLabelOf(paragraph, control),
            GroupKey = groupKey,
        });

        slot.Elements.Add(control);
        if (control is W.SdtBlock)
            slot.Paragraphs.AddRange(control.Descendants<W.Paragraph>());
    }

    /// <summary>
    /// Visits the content of a content control which takes no value itself, e.g., a group of controls.
    /// </summary>
    private void VisitContentOf(OpenXmlElement? content, W.Paragraph? paragraph, WordOutlineContext context)
    {
        switch (content)
        {
            case W.SdtContentBlock block:
                this.VisitContainer(block, context);
                break;

            case W.SdtContentRun run when paragraph is not null:
                foreach (var control in OutermostOf<W.SdtRun>(run))
                    this.VisitContentControl(control, paragraph, context);

                break;

            case W.SdtContentCell cells:
                foreach (var cell in cells.Elements<W.TableCell>())
                    this.VisitContainer(cell, context with { IsInTable = true });

                break;
        }
    }

    private void VisitField(WordField field, WordOutlineContext context)
    {
        if (field.Begin is { } begin && WordOutlineText.IsHidden(begin))
            return;

        if (field.FormData is { } form)
        {
            this.VisitFormField(field, form, context);
            return;
        }

        var keyword = field.Keyword;
        if (keyword is "REF")
        {
            this.AddReference(field.Argument, field);
            return;
        }

        var type = keyword;
        if (!FIELDS_WITH_SLOTS.Contains(type))
        {
            // The short form of a reference names only the bookmark, e.g., { Recipient }:
            if (keyword.Length > 0 && !FIELDS_WITHOUT_SLOTS.Contains(keyword) && WordFieldInstruction.TokensOf(field.Instruction) is [var bookmark, ..] && this.bookmarkNames.Contains(bookmark))
                this.AddReference(bookmark, field);

            return;
        }

        var tokens = WordFieldInstruction.TokensOf(field.Instruction);
        var name = type switch
        {
            "DATE" or "TIME" or "FILLIN" => null,

            _ => field.Argument is { Length: > 0 } argument ? argument : null,
        };

        var hint = type switch
        {
            "DATE" or "TIME" => field.DatePicture is { Length: > 0 } picture ? $"format {picture}" : null,
            "FILLIN" => field.Argument is { Length: > 0 } prompt ? prompt : null,
            "ASK" => tokens.Count > 2 && !tokens[2].StartsWith('\\') ? tokens[2] : null,

            _ => null,
        };

        var slot = this.Add(new WordPendingSlot
        {
            Kind = WordSlotKind.FIELD,
            Type = type,
            Context = context,
            Style = this.StyleNameOf(field.Paragraph),
            Sample = field.Result,
            Name = name,
            Hint = hint,
            InlineLabel = this.InlineLabelOf(field.Paragraph, (OpenXmlElement?)field.Begin ?? field.Simple!),
            GroupKey = name is null || type is "ASK" ? null : $"{type}|{name.ToUpperInvariant()}",
        });

        slot.Elements.Add((OpenXmlElement?)field.Begin ?? field.Simple!);
        slot.Fields.Add(field);
    }

    private void VisitFormField(WordField field, W.FormFieldData form, WordOutlineContext context)
    {
        var name = form.GetFirstChild<W.FormFieldName>()?.Val?.Value;
        var hints = new List<string>();
        if (form.GetFirstChild<W.HelpText>()?.Val?.Value is { Length: > 0 } help)
            hints.Add(help);

        if (form.GetFirstChild<W.StatusText>()?.Val?.Value is { Length: > 0 } status && !hints.Contains(status))
            hints.Add(status);

        string type;
        var sample = field.Result;
        List<string>? choices = null;
        int? maxLength = null;
        if (form.GetFirstChild<W.CheckBox>() is { } checkBox)
        {
            type = "checkbox";
            var isChecked = checkBox.GetFirstChild<W.Checked>() is { } state ? state.IsOn : checkBox.GetFirstChild<W.DefaultCheckBoxFormFieldState>().IsOn;
            sample = isChecked ? "checked" : "unchecked";
        }
        else if (form.GetFirstChild<W.DropDownListFormField>() is { } dropDown)
        {
            type = "dropdown";
            choices = dropDown.Elements<W.ListEntryFormField>().Select(entry => entry.Val?.Value ?? string.Empty).ToList();
            var selected = dropDown.GetFirstChild<W.DropDownListSelection>()?.Val?.Value ?? 0;
            sample = selected >= 0 && selected < choices.Count ? choices[selected] : string.Empty;
        }
        else
        {
            var input = form.GetFirstChild<W.TextInput>();
            var kind = input?.GetFirstChild<W.TextBoxFormFieldType>()?.Val?.Value;

            // A field which shows the current date or time, or calculates its value, takes none:
            if (kind == W.TextBoxFormFieldValues.CurrentDate || kind == W.TextBoxFormFieldValues.CurrentTime || kind == W.TextBoxFormFieldValues.Calculated)
                return;

            type = kind == W.TextBoxFormFieldValues.Number ? "number" : kind == W.TextBoxFormFieldValues.Date ? "date" : "text";
            if (input?.GetFirstChild<W.MaxLength>()?.Val?.Value is > 0 and var length)
                maxLength = length;

            if (input?.GetFirstChild<W.Format>()?.Val?.Value is { Length: > 0 } format)
                hints.Add($"format {format}");
        }

        var slot = this.Add(new WordPendingSlot
        {
            Kind = WordSlotKind.FORM_FIELD,
            Type = type,
            Context = context,
            Style = this.StyleNameOf(field.Paragraph),
            Sample = sample,
            Name = name,
            Hint = hints.Count > 0 ? string.Join("; ", hints) : null,
            Choices = choices,
            MaxLength = maxLength,
            InlineLabel = this.InlineLabelOf(field.Paragraph, field.Begin!),
        });

        slot.Elements.Add(field.Begin!);
        slot.Fields.Add(field);
    }

    /// <summary>
    /// Visits the bookmarks which start in a paragraph: around a value, at an empty place, or around whole paragraphs.
    /// </summary>
    /// <remarks>
    /// Bookmarks whose names start with an underscore are those Word keeps for itself, e.g., of a table of contents.
    /// The bookmark of a form field belongs to the form field, and one around a field, a content control, or a
    /// placeholder of AI Studio to those, as a cell or a text box with a placeholder is no slot either: otherwise, a
    /// value of the bookmark and one of the placeholder would meet in the same text. For the same reason, a bookmark
    /// around paragraphs which hold a slot of their own is none, e.g., one around an address with a field for the name:
    /// filling or clearing the bookmark would take the value of the field along.
    /// </remarks>
    private void VisitBookmarks(W.Paragraph paragraph, WordOutlineContext context)
    {
        foreach (var start in paragraph.OwnDescendants<W.BookmarkStart>())
        {
            if (start.Name?.Value is not { Length: > 0 } name || name.StartsWith('_') || this.formFieldNames.Contains(name))
                continue;

            if (start.Ancestors<W.SdtRun>().Any() || start.Id?.Value is not { } id || !this.bookmarkEnds.TryGetValue(id, out var end))
                continue;

            var endParagraph = end.Ancestors<W.Paragraph>().FirstOrDefault();
            if (endParagraph == paragraph)
            {
                if (HoldsSlotsBetween(paragraph, start, end))
                    continue;

                var text = WordOutlineText.Between(paragraph, start, end);
                var slot = this.Add(new WordPendingSlot
                {
                    Kind = WordSlotKind.BOOKMARK,
                    Type = text.Trim().Length is 0 ? "empty place" : "text",
                    Context = context,
                    Style = this.StyleNameOf(paragraph),
                    Sample = text,
                    Name = name,
                    InlineLabel = this.InlineLabelOf(paragraph, start),
                    BookmarkEnd = end,
                });

                slot.Elements.Add(start);
                continue;
            }

            // A bookmark around whole paragraphs of the same container, e.g., the text of a letter:
            if (endParagraph?.Parent is null || endParagraph.Parent != paragraph.Parent)
                continue;

            var paragraphs = new List<W.Paragraph> { paragraph };
            for (var next = paragraph.NextSibling(); next is not null && paragraphs.Count <= MAX_BOOKMARK_PARAGRAPHS; next = next.NextSibling())
            {
                if (next is W.Paragraph following)
                {
                    paragraphs.Add(following);
                    if (following == endParagraph)
                        break;
                }
                else if (IsBlock(next))
                    break;
            }

            if (paragraphs[^1] != endParagraph || !TrimToWholeParagraphs(paragraphs, start, end) || paragraphs.Any(covered => this.HoldsSlots(covered, start)))
                continue;

            var covered = this.Add(new WordPendingSlot
            {
                Kind = WordSlotKind.BOOKMARK,
                Type = "paragraphs",
                Context = context,
                Style = this.StyleNameOf(paragraph),
                Sample = string.Join('\n', paragraphs.Select(WordOutlineText.OfParagraph)),
                Name = name,
                Lines = paragraphs.Count,
                InlineLabel = this.PreviousParagraphLabelOf(paragraph),
                BookmarkEnd = end,
            });

            covered.Elements.Add(start);
            covered.Paragraphs.AddRange(paragraphs);
            this.coveredParagraphs.UnionWith(paragraphs);
        }
    }

    /// <summary>
    /// Leaves only the paragraphs which a bookmark around several paragraphs covers as a whole.
    /// </summary>
    /// <remarks>
    /// Word ends a bookmark around whole paragraphs at the start of the paragraph after them, e.g., before the closing
    /// of a letter, and a bookmark may start behind the text of a paragraph. Such a paragraph is no part of the
    /// bookmark, and filling the bookmark must not take it along. A bookmark which starts or ends between the texts of a
    /// paragraph covers only a part of it, so it is no place of paragraphs at all.
    /// </remarks>
    /// <param name="paragraphs">The paragraphs from the one with the start to the one with the end; the method removes those the bookmark only touches.</param>
    /// <param name="start">The start of the bookmark.</param>
    /// <param name="end">The end of the bookmark.</param>
    /// <returns>Whether at least one paragraph is covered as a whole, and no other one only in part.</returns>
    private static bool TrimToWholeParagraphs(List<W.Paragraph> paragraphs, W.BookmarkStart start, W.BookmarkEnd end)
    {
        var first = paragraphs[0];
        var last = paragraphs[^1];
        var hasTextBeforeStart = !string.IsNullOrWhiteSpace(WordOutlineText.Between(first, null, start));
        var hasTextAfterStart = !string.IsNullOrWhiteSpace(WordOutlineText.Between(first, start, null));
        var hasTextBeforeEnd = !string.IsNullOrWhiteSpace(WordOutlineText.Between(last, null, end));
        var hasTextAfterEnd = !string.IsNullOrWhiteSpace(WordOutlineText.Between(last, end, null));
        if (hasTextBeforeStart && hasTextAfterStart || hasTextBeforeEnd && hasTextAfterEnd)
            return false;

        if (!hasTextBeforeEnd)
            paragraphs.RemoveAt(paragraphs.Count - 1);

        if (hasTextBeforeStart && paragraphs.Count > 0)
            paragraphs.RemoveAt(0);

        return paragraphs.Count > 0;
    }

    /// <summary>
    /// Determines whether a field, a content control, or a placeholder of AI Studio lies between two elements of a paragraph.
    /// </summary>
    private static bool HoldsSlotsBetween(W.Paragraph paragraph, OpenXmlElement start, OpenXmlElement end)
    {
        if (PlaceholderMarkers.HasAny(WordOutlineText.Between(paragraph, start, end)))
            return true;

        var isInside = false;
        foreach (var element in paragraph.Descendants())
        {
            if (element == start)
                isInside = true;
            else if (element == end)
                return false;
            else if (isInside && StartsSlot(element))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Determines whether a paragraph which a bookmark covers as a whole holds what may be a slot of its own: a field, a
    /// content control, another bookmark, a text box, a placeholder of AI Studio, or the line of a frame.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="start">The start of the bookmark which covers it.</param>
    private bool HoldsSlots(W.Paragraph paragraph, W.BookmarkStart start) =>
        PlaceholderMarkers.HasAny(WordOutlineText.OfParagraph(paragraph))
        || this.FrameOf(paragraph) is not null
        || TextBoxesOf(paragraph).Any()
        || paragraph.Descendants().Any(element => StartsSlot(element) || element is W.BookmarkStart other && other != start && other.Name?.Value is { Length: > 0 } name && !name.StartsWith('_'));

    /// <summary>
    /// Determines whether an element starts a field or a content control within a paragraph.
    /// </summary>
    private static bool StartsSlot(OpenXmlElement element) => element is W.SdtRun or W.SimpleField || element is W.FieldChar fieldChar && fieldChar.FieldCharType?.Value == W.FieldCharValues.Begin;

    /// <summary>
    /// Visits the text boxes of a paragraph: their text becomes a label, and in the body a slot, unless they hold slots of their own.
    /// </summary>
    /// <remarks>
    /// A shape of Word 2010 and later comes with the older markup (VML) as an alternative for older versions, which
    /// holds a copy of its text. Only the newer one counts, and the older one only when the file has nothing else.
    /// </remarks>
    private void VisitTextBoxes(W.Paragraph paragraph, WordOutlineContext context)
    {
        foreach (var box in TextBoxesOf(paragraph))
        {
            var place = box.Ancestors<DW.Anchor>().FirstOrDefault() is { } anchor ? WordOutlineGeometry.BoxOf(anchor, context.Area) : null;
            var inBox = context with { TextBox = place, IsInTextBox = true };
            var occurrencesBefore = this.occurrences;
            var currentFrameBefore = this.currentFrame;
            this.currentFrame = null;
            this.VisitContainer(box, inBox);
            this.currentFrame = currentFrameBefore;

            var lines = box.Elements<W.Paragraph>().Select(WordOutlineText.OfParagraph).ToList();
            if (place is { } where && lines.Any(line => line.Trim().Length > 0))
                this.labels.Add(new WordOutlineLabel(context.Surface, context.Part, where, lines, box));

            if (this.occurrences > occurrencesBefore || !context.IsBody)
                continue;

            var slot = this.Add(new WordPendingSlot
            {
                Kind = WordSlotKind.TEXT_BOX,
                Type = "text",
                Context = inBox,
                Style = this.StyleNameOf(box.Elements<W.Paragraph>().FirstOrDefault()),
                Sample = string.Join('\n', lines),
                Lines = Math.Max(1, lines.Count),
                Box = place,
            });

            slot.Elements.Add(box);
            slot.Paragraphs.AddRange(box.Elements<W.Paragraph>());
        }
    }

    /// <summary>
    /// Returns the outermost text boxes of a paragraph, without the copies in the older markup of shapes.
    /// </summary>
    private static IEnumerable<W.TextBoxContent> TextBoxesOf(OpenXmlElement element)
    {
        foreach (var child in element.ChildElements)
        {
            if (child is AlternateContentFallback)
                continue;

            if (child is W.TextBoxContent box)
            {
                yield return box;
                continue;
            }

            foreach (var descendant in TextBoxesOf(child))
                yield return descendant;
        }
    }

    /// <summary>
    /// Returns the outermost elements of a kind within an element, apart from those in text boxes and in the older markup of shapes.
    /// </summary>
    private static IEnumerable<T> OutermostOf<T>(OpenXmlElement element) where T : OpenXmlElement
    {
        foreach (var child in element.ChildElements)
        {
            if (child is W.TextBoxContent or AlternateContentFallback)
                continue;

            if (child is T match)
            {
                yield return match;
                continue;
            }

            foreach (var descendant in OutermostOf<T>(child))
                yield return descendant;
        }
    }

    private static List<string> ChoicesOf(IEnumerable<W.ListItem> items) => items.Select(item => item.DisplayText?.Value ?? item.Value?.Value ?? string.Empty).Where(choice => choice.Length > 0).ToList();

    /// <summary>
    /// Adds a slot, or a further occurrence to the slot of its group.
    /// </summary>
    /// <returns>The slot which takes the elements of the occurrence.</returns>
    private WordPendingSlot Add(WordPendingSlot slot)
    {
        this.occurrences++;
        if (slot.GroupKey is { } key)
        {
            if (this.groups.TryGetValue(key, out var group))
                return group;

            this.groups[key] = slot;
        }

        this.slots.Add(slot);
        return slot;
    }

    private void AddReference(string bookmark, WordField field)
    {
        if (bookmark.Length is 0)
            return;

        if (!this.references.TryGetValue(bookmark, out var fields))
            this.references[bookmark] = fields = [];

        fields.Add(field);
    }

    /// <summary>
    /// Returns the text which labels a slot within a paragraph: the text before it, or the cell left of its cell, or the paragraph before.
    /// </summary>
    private string? InlineLabelOf(W.Paragraph paragraph, OpenXmlElement element)
    {
        var before = WordOutlineText.Before(paragraph, element).Split('\t', '\n').Select(part => part.Trim()).LastOrDefault(part => part.Length > 0);
        if (before is not null)
            return WordOutlineText.Shorten(before, MAX_LABEL_LENGTH);

        if (paragraph.Parent is W.TableCell cell && cell.GetFirstChild<W.Paragraph>() == paragraph && cell.PreviousSibling<W.TableCell>() is { } left)
        {
            var text = WordOutlineText.Of(left).Trim();
            if (text.Length is > 0 and <= MAX_CELL_LABEL_LENGTH)
                return text;
        }

        // The paragraphs of a frame lie elsewhere on the page than the one before them:
        return this.currentFrame is null ? this.PreviousParagraphLabelOf(paragraph) : null;
    }

    /// <summary>
    /// Returns the text of the paragraph right before a paragraph, when it is short enough to label it.
    /// </summary>
    private string? PreviousParagraphLabelOf(W.Paragraph paragraph)
    {
        if (paragraph.PreviousSibling() is not W.Paragraph previous || this.coveredParagraphs.Contains(previous) || WordFields.Of(previous).Count > 0)
            return null;

        var text = WordOutlineText.OfParagraph(previous).Trim();
        return text.Length is > 0 and <= MAX_LABEL_LENGTH ? text : null;
    }

    /// <summary>
    /// Returns the name of the paragraph style of a paragraph, as Word names it; null for the default style.
    /// </summary>
    private string? StyleNameOf(W.Paragraph? paragraph)
    {
        if (paragraph?.ParagraphProperties?.ParagraphStyleId?.Val?.Value is not { } id || id == this.defaultParagraphStyleId)
            return null;

        return this.paragraphStyles.TryGetValue(id, out var style) ? style.StyleName?.Val?.Value ?? id : id;
    }

    /// <summary>
    /// Returns the frame properties of a paragraph, its own or those of its style; null for a paragraph outside a frame, or a drop cap.
    /// </summary>
    private W.FrameProperties? FrameOf(W.Paragraph paragraph)
    {
        var frame = paragraph.ParagraphProperties?.FrameProperties;
        var styleId = paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value ?? this.defaultParagraphStyleId;
        for (var depth = 0; frame is null && styleId is not null && depth < 10 && this.paragraphStyles.TryGetValue(styleId, out var style); depth++)
        {
            frame = style.StyleParagraphProperties?.FrameProperties;
            styleId = style.BasedOn?.Val?.Value;
        }

        return frame?.DropCap is { } dropCap && dropCap.Value != W.DropCapLocationValues.None ? null : frame;
    }

    /// <summary>
    /// Returns the level of a heading, starting with 1, from the outline level of the paragraph or of its style; null for any other block.
    /// </summary>
    private int? HeadingLevelOf(OpenXmlElement block)
    {
        if (block is not W.Paragraph paragraph)
            return null;

        var level = paragraph.ParagraphProperties?.OutlineLevel?.Val?.Value;
        var styleId = paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value;
        for (var depth = 0; level is null && styleId is not null && depth < 10 && this.paragraphStyles.TryGetValue(styleId, out var style); depth++)
        {
            level = style.StyleParagraphProperties?.OutlineLevel?.Val?.Value;
            styleId = style.BasedOn?.Val?.Value;
        }

        // Level 9 is the body text:
        return level is >= 0 and < 9 ? level + 1 : null;
    }
}