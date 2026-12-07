using System.Globalization;

using AIStudio.Settings.DataModel;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

using W = DocumentFormat.OpenXml.Wordprocessing;
using W14 = DocumentFormat.OpenXml.Office2010.Word;

namespace AIStudio.Tools.Word;

/// <summary>
/// Fills the slots of a Word template, as a checked plan says.
/// </summary>
/// <remarks>
/// The filler works on the document the map was read from, opened for editing. It first works out the change of
/// every slot, then changes the document: a slot whose markup it cannot fill stays as it is, but never half filled.
/// The SDK saves a document as it is when it closes, so a caller which falls back to another way of writing
/// starts again with a new skeleton of the template. Fill fills a template as a whole: its slots, see FillSlots, and
/// its regions, see WordTemplateFiller.Regions.cs.
/// </remarks>
internal static partial class WordTemplateFiller
{
    /// <summary>
    /// The symbol of a checked check box when the control states none: a ballot box with an X.
    /// </summary>
    private const int CHECKED_SYMBOL = 0x2612;

    /// <summary>
    /// The symbol of an unchecked check box when the control states none: an empty ballot box.
    /// </summary>
    private const int UNCHECKED_SYMBOL = 0x2610;

    /// <summary>
    /// How Word stores a date in a store bound to a date control which states nothing else.
    /// </summary>
    private const string STORED_DATE_TIME = "yyyy-MM-dd'T'HH':'mm':'ss'Z'";

    private const string STORED_DATE = "yyyy-MM-dd";

    /// <summary>
    /// What a text form field shows when it is empty, as Word writes it: five spaces of the width of an n.
    /// </summary>
    private static readonly string EMPTY_FORM_TEXT = new((char)0x2002, 5);

    /// <summary>
    /// Fills the slots of a template with the values of a plan.
    /// </summary>
    /// <remarks>
    /// After the slots, the fields which repeat a filled bookmark get its new text, e.g., REF fields in the headers;
    /// a field whose bookmark is missing becomes text, since Word would show an error once it updates the field.
    /// Last, the slots which stay unfilled are cleared, kept, or marked, as unfilledFields says. So are the slots whose
    /// value the filler cannot write, e.g., a bookmark which ends within a link, as far as their sample allows; the
    /// caller tells the user about them, since the document lacks a value which the plan gave.
    /// </remarks>
    /// <param name="document">The template, opened for editing.</param>
    /// <param name="map">Where the slots lie in this document, read from it before any change.</param>
    /// <param name="plan">What goes into the slots.</param>
    /// <param name="unfilledFields">What becomes of the slots which stay unfilled.</param>
    /// <param name="culture">The culture of the language of the template, for dates of places which state no language of their own.</param>
    /// <param name="runningHeads">The headings of the content which the running heads of the template show; null for none.</param>
    /// <returns>The IDs of the slots whose value of the plan the document lacks, because the template marks them in a way the filler cannot write; in the order of the template.</returns>
    public static IReadOnlyList<string> FillSlots(WordprocessingDocument document, WordTemplateMap map, WordFillPlan plan, UnfilledFieldsBehavior unfilledFields, CultureInfo culture, WordRunningHeads? runningHeads = null)
    {
        var mainPart = document.MainDocumentPart ?? throw new InvalidOperationException("The Word template has no main document part.");
        var context = new FillContext(document, new WordStores(), WordSlotText.PlaceholderStyleIdsOf(mainPart), culture, runningHeads ?? WordRunningHeads.NONE);
        var edits = new List<Action>();
        var unsupported = new List<string>();
        var repeated = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, handle) in map.Slots)
        {
            // A slot which takes blocks of the content is filled together with the regions, and the placeholders of a
            // paragraph change together, see PlaceholderEditsOf:
            if (handle.Slot.Kind is WordSlotKind.PLACEHOLDER || !plan.Slots.TryGetValue(id, out var fill) || fill.Blocks.Count > 0)
                continue;

            var edit = handle.Slot.Kind switch
            {
                WordSlotKind.FORM_FIELD => FormFieldEditOf(handle, fill, context),
                WordSlotKind.CONTENT_CONTROL => ContentControlEditOf(handle, fill, context),
                WordSlotKind.FIELD => FieldEditOf(handle, fill, context),
                WordSlotKind.BOOKMARK => BookmarkEditOf(handle, fill, context),
                WordSlotKind.FRAME => ParagraphsEditOf(handle.Paragraphs, fill.Text.Split('\n'), context, keepsParagraphs: true),
                WordSlotKind.TABLE_CELL => ParagraphsEditOf(handle.Paragraphs, fill.Text.Split('\n'), context, keepsParagraphs: false),
                WordSlotKind.TEXT_BOX => TextBoxEditOf(handle, fill, context),
                WordSlotKind.PARAGRAPH => ParagraphsEditOf(handle.Paragraphs, [fill.Text], context, keepsParagraphs: true),

                _ => null,
            };

            if (edit is null)
            {
                unsupported.Add(id);
                if (UnfilledEditOf(handle, unfilledFields, context) is { } unfilledEdit)
                    edits.Add(unfilledEdit);

                continue;
            }

            edits.Add(edit);
            if (RepeatedTextOf(handle, fill, context) is { } text)
                foreach (var name in RepeatedBookmarksOf(handle))
                    repeated[name] = text;
        }

        // The placeholders of a paragraph whose text changed in a way they no longer fit run last; their IDs join the
        // unsupported ones while the edits run:
        var unwrittenPlaceholders = new List<string>();
        edits.AddRange(PlaceholderEditsOf(map, plan, unfilledFields, context, unwrittenPlaceholders));

        var bookmarks = mainPart.Document?.Descendants<W.BookmarkStart>().Select(start => start.Name?.Value).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        foreach (var (name, text) in repeated)
            foreach (var reference in map.References.TryGetValue(name, out var fields) ? fields : [])
                if (ReferenceEditOf(reference, text, bookmarks.Contains(name), context) is { } edit)
                    edits.Add(edit);

        foreach (var id in plan.Unfilled)
            if (map.Slots.TryGetValue(id, out var handle) && handle.Slot.Kind is not WordSlotKind.PLACEHOLDER && UnfilledEditOf(handle, unfilledFields, context) is { } edit)
                edits.Add(edit);

        foreach (var edit in edits)
            edit();

        // The values of the document properties and of bound content controls went into one copy of each store:
        context.Stores.Save();

        var unwritten = unsupported.Concat(unwrittenPlaceholders).ToHashSet(StringComparer.Ordinal);
        return map.Slots.Keys.Where(unwritten.Contains).ToList();
    }

    /// <summary>
    /// Works out how to fill a field: the property a DOCPROPERTY field shows and its result, the variable of a
    /// DOCVARIABLE field, or the text which replaces a field that would ask for its value or update it.
    /// </summary>
    /// <remarks>
    /// A DATE field which holds the value of the document, e.g., the date of a letter, becomes text, so that it keeps
    /// its date; one which Word should update has the role of fixed text and is no slot to fill. FILLIN and ASK fields
    /// would ask for their value again, and a MERGEFIELD has no source of data in the document, so they become text.
    /// </remarks>
    /// <returns>The change; null when a field of the slot cannot take the value.</returns>
    private static Action? FieldEditOf(WordSlotHandle handle, WordSlotFill fill, FillContext context)
    {
        if (handle.Fields.Count is 0 || fill.Text.Length is 0)
            return null;

        var type = handle.Slot.Type;
        var variable = type is "DOCVARIABLE" ? VariableOf(context.Document, handle.Fields[0].Argument) : null;
        var edits = new List<Action>();
        foreach (var field in handle.Fields)
        {
            var edit = type switch
            {
                "DOCPROPERTY" => WordFieldResults.ResultEditOf(field, WordFieldResults.Formatted(fill.Text, field.Instruction, context.Culture), context.PlaceholderStyleIds),
                "DOCVARIABLE" when variable is not null => WordFieldResults.ResultEditOf(field, WordFieldResults.Formatted(fill.Text, field.Instruction, context.Culture), context.PlaceholderStyleIds),
                "DATE" or "TIME" => WordFieldResults.ResolveEditOf(field, fill.Date is { } date && field.DatePicture is { Length: > 0 } picture ? WordDates.Write(date, picture, context.Culture) : fill.Text, context.PlaceholderStyleIds),
                "ASK" => WordFieldResults.ResolveEditOf(field, string.Empty, context.PlaceholderStyleIds),

                _ => WordFieldResults.ResolveEditOf(field, WordFieldResults.Formatted(fill.Text, field.Instruction, context.Culture), context.PlaceholderStyleIds),
            };

            if (edit is null)
                return null;

            edits.Add(edit);
        }

        var name = handle.Fields[0].Argument;
        return () =>
        {
            if (type is "DOCPROPERTY" && name.Length > 0)
                WordDocumentProperties.Write(context.Document, context.Stores, name, fill.Text);
            else if (variable is not null)
                variable.Val = fill.Text;

            foreach (var edit in edits)
                edit();
        };
    }

    /// <summary>
    /// Works out how a field which repeats a filled bookmark shows its new text, e.g., a REF field in a header.
    /// </summary>
    /// <param name="reference">The field.</param>
    /// <param name="text">The new text of the bookmark.</param>
    /// <param name="hasBookmark">Whether the document holds the bookmark; without it, the field becomes text.</param>
    /// <param name="context">What the fills share.</param>
    /// <returns>The change; null when the runs of the field span several parents.</returns>
    private static Action? ReferenceEditOf(WordField reference, string text, bool hasBookmark, FillContext context)
    {
        var shown = WordFieldResults.Formatted(text, reference.Instruction, context.Culture);
        return hasBookmark ? WordFieldResults.ResultEditOf(reference, shown, context.PlaceholderStyleIds) : WordFieldResults.ResolveEditOf(reference, shown, context.PlaceholderStyleIds);
    }

    /// <summary>
    /// Returns the text which fields repeating a slot show: that of a bookmark, of a text form field, the answer of an
    /// ASK field, or what a content control shows.
    /// </summary>
    private static string? RepeatedTextOf(WordSlotHandle handle, WordSlotFill fill, FillContext context) => handle.Slot.Kind switch
    {
        WordSlotKind.BOOKMARK => fill.Text,
        WordSlotKind.FORM_FIELD when handle.Fields is [{ FormData: { } data }] && data.GetFirstChild<W.TextInput>() is { } input => FormTextOf(input, fill, context),
        WordSlotKind.FIELD when handle.Slot.Type is "ASK" => fill.Text,
        WordSlotKind.CONTENT_CONTROL when handle.Elements is [var control, ..] && control.GetFirstChild<W.SdtProperties>() is { } properties => ControlFillOf(properties, fill, context)?.Text,

        _ => null,
    };

    /// <summary>
    /// Returns the names of the bookmarks which fields repeat when they repeat a slot: the name of the slot, or the
    /// bookmarks within the content of its content controls, which keep covering it, see ReplaceContent.
    /// </summary>
    private static IEnumerable<string> RepeatedBookmarksOf(WordSlotHandle handle) => handle.Slot.Kind switch
    {
        WordSlotKind.CONTENT_CONTROL => BookmarksWithin(handle.Elements),
        _ when handle.Slot.Name is { } name => [name],

        _ => [],
    };

    /// <summary>
    /// Returns the text a text form field shows for a value: a date in the format of the field, any other value as it is.
    /// </summary>
    private static string FormTextOf(W.TextInput input, WordSlotFill fill, FillContext context)
    {
        var isDate = input.GetFirstChild<W.TextBoxFormFieldType>()?.Val?.Value == W.TextBoxFormFieldValues.Date;
        return isDate && fill.Date is { } date && input.GetFirstChild<W.Format>()?.Val?.Value is { Length: > 0 } picture
            ? WordDates.Write(date, picture, context.Culture)
            : fill.Text;
    }

    /// <summary>
    /// Works out what becomes of a slot which stays unfilled: its sample goes, or is marked in yellow, or stays.
    /// </summary>
    /// <remarks>
    /// Fields stay as they are when they are cleared, because Word updates them anyway. A check box, a list, and a
    /// content control which shows its placeholder have no sample to clear. A cleared text box loses its copy in the
    /// older markup of shapes as well, which would still show the sample.
    /// </remarks>
    /// <returns>The change; null when nothing changes.</returns>
    private static Action? UnfilledEditOf(WordSlotHandle handle, UnfilledFieldsBehavior unfilledFields, FillContext context)
    {
        if (unfilledFields is UnfilledFieldsBehavior.HIGHLIGHT_SAMPLE)
        {
            var runs = SampleRunsOf(handle).Where(run => run.ChildElements.Any(child => child is W.Text or W.TabChar or W.SymbolChar or W.FieldChar)).ToList();
            return runs.Count is 0 ? null : () => runs.ForEach(Highlight);
        }

        if (unfilledFields is not UnfilledFieldsBehavior.CLEAR)
            return null;

        switch (handle.Slot.Kind)
        {
            case WordSlotKind.FORM_FIELD when handle.Fields is [{ FormData: { } data } field] && data.GetFirstChild<W.TextInput>() is { } input:
                var clearResult = WordFieldResults.ResultEditOf(field, EMPTY_FORM_TEXT, context.PlaceholderStyleIds);
                return clearResult is null ? null : () =>
                {
                    clearResult();
                    input.RemoveAllChildren<W.DefaultTextBoxFormFieldString>();
                };

            case WordSlotKind.CONTENT_CONTROL:
                var controls = handle.Elements
                    .Where(control => control.GetFirstChild<W.SdtProperties>() is { } properties && properties.GetFirstChild<W.ShowingPlaceholder>() is null && properties.GetFirstChild<W14.SdtContentCheckBox>() is null && properties.GetFirstChild<W.SdtContentDropDownList>() is null)
                    .Select(ContentOf)
                    .OfType<OpenXmlElement>()
                    .ToList();

                return controls.Count is 0 ? null : () => controls.ForEach(content => ReplaceContent(content, string.Empty, WordSlotText.LookOf(content.Descendants<W.Run>(), null, context.PlaceholderStyleIds)));

            case WordSlotKind.BOOKMARK when handle.Paragraphs.Count is 0 && handle.Elements is [W.BookmarkStart start] && handle.BookmarkEnd is { } end && end.Parent == start.Parent:
                var between = start.ElementsAfter().TakeWhile(element => element != end).Where(element => !WordParagraphText.MarksRange(element)).ToList();
                return () => between.ForEach(element => element.Remove());

            case WordSlotKind.TEXT_BOX when handle.Paragraphs.Count > 0:
                var olderCopy = OlderCopyOfTextBox(handle.Paragraphs[0]);
                return () =>
                {
                    WordParagraphText.Replace(handle.Paragraphs, [string.Empty], null, keepsParagraphs: false);
                    RemoveOlderCopy(olderCopy);
                };

            case WordSlotKind.BOOKMARK or WordSlotKind.TABLE_CELL when handle.Paragraphs.Count > 0:
                return () => WordParagraphText.Replace(handle.Paragraphs, [string.Empty], null, keepsParagraphs: false);

            case WordSlotKind.FRAME or WordSlotKind.PARAGRAPH when handle.Paragraphs.Count > 0:
                return () => WordParagraphText.Replace(handle.Paragraphs, [string.Empty], null, keepsParagraphs: true);

            default:
                return null;
        }
    }

    /// <summary>
    /// Returns the runs which show the sample of a slot.
    /// </summary>
    private static IEnumerable<W.Run> SampleRunsOf(WordSlotHandle handle) => handle.Slot.Kind switch
    {
        WordSlotKind.FORM_FIELD or WordSlotKind.FIELD => handle.Fields.SelectMany(WordFieldResults.ShownRunsOf),
        WordSlotKind.CONTENT_CONTROL => handle.Elements.Select(ContentOf).OfType<OpenXmlElement>().SelectMany(content => content.Descendants<W.Run>()),
        WordSlotKind.BOOKMARK when handle.Paragraphs.Count is 0 && handle.Elements is [W.BookmarkStart start] && handle.BookmarkEnd is { } end => RunsBetween(start, end),

        _ => handle.Paragraphs.SelectMany(paragraph => paragraph.OwnDescendants<W.Run>()),
    };

    /// <summary>
    /// Returns the runs between the start and the end of a bookmark within a paragraph, also when one of them lies
    /// deeper than the other, e.g., the end within a link.
    /// </summary>
    /// <returns>The runs; none when the start and the end lie in different paragraphs.</returns>
    private static IEnumerable<W.Run> RunsBetween(W.BookmarkStart start, W.BookmarkEnd end)
    {
        if (start.Ancestors<W.Paragraph>().FirstOrDefault() is not { } paragraph || end.Ancestors<W.Paragraph>().FirstOrDefault() != paragraph)
            return [];

        return paragraph.OwnDescendants<OpenXmlElement>().SkipWhile(element => element != start).TakeWhile(element => element != end).OfType<W.Run>();
    }

    /// <summary>
    /// Marks a run in yellow, so that whoever edits the document finds the sample which nobody filled.
    /// </summary>
    /// <remarks>
    /// The mark goes before the properties which follow it in the schema, among them those of other namespaces, e.g.,
    /// the ligatures of Word 2010 and later, which come after all properties of the older versions.
    /// </remarks>
    private static void Highlight(W.Run run)
    {
        var properties = run.RunProperties ?? run.PrependChild(new W.RunProperties());
        properties.RemoveAllChildren<W.Highlight>();
        properties.InsertBeforeFirst(new W.Highlight { Val = W.HighlightColorValues.Yellow }, element => element is W.Underline or W.TextEffect or W.Border or W.Shading or W.FitText or W.VerticalTextAlignment or W.RightToLeftText or W.ComplexScript or W.Emphasis or W.Languages or W.EastAsianLayout or W.SpecVanish or W.OfficeMath or W.RunPropertiesChange || element.NamespaceUri != properties.NamespaceUri);
    }

    private static W.DocumentVariable? VariableOf(WordprocessingDocument document, string name) => document.MainDocumentPart?.DocumentSettingsPart?.Settings?.GetFirstChild<W.DocumentVariables>()?
        .Elements<W.DocumentVariable>()
        .FirstOrDefault(variable => string.Equals(variable.Name?.Value, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Works out how to fill a form field of the older kind: text, a check box, or a list.
    /// </summary>
    /// <returns>The change; null when the field cannot take the value.</returns>
    private static Action? FormFieldEditOf(WordSlotHandle handle, WordSlotFill fill, FillContext context)
    {
        if (handle.Fields is not [var field] || field.FormData is not { } data)
            return null;

        if (data.GetFirstChild<W.CheckBox>() is { } checkBox)
            return fill.IsChecked is { } isChecked ? () => SetChecked(checkBox, isChecked) : null;

        if (data.GetFirstChild<W.DropDownListFormField>() is { } dropDown)
        {
            var index = dropDown.Elements<W.ListEntryFormField>().Select(entry => WordTemplateOutlineReader.ChoiceOf(entry.Val?.Value ?? string.Empty)).ToList().IndexOf(fill.Text);
            return index < 0 ? null : () => SetSelection(dropDown, index);
        }

        var input = data.GetFirstChild<W.TextInput>();
        var text = input is null ? fill.Text : FormTextOf(input, fill, context);

        // The plan checked the length of a text, but a date or a time takes the format of the field, which may be longer:
        if (input?.GetFirstChild<W.MaxLength>()?.Val?.Value is > 0 and var maxLength && text.Length > maxLength)
            return null;

        var replaceResult = WordFieldResults.ResultEditOf(field, text, context.PlaceholderStyleIds);
        if (replaceResult is null)
            return null;

        return () =>
        {
            replaceResult();
            if (input is not null)
                SetDefault(input, text);
        };
    }

    /// <summary>
    /// Works out how to fill a bookmark: the text between its start and its end within a paragraph, an empty place,
    /// or whole paragraphs.
    /// </summary>
    /// <remarks>
    /// The new text goes between the start and the end of the bookmark, so that the fields which repeat the bookmark,
    /// e.g., REF fields in the headers, show it as well. Marks of other ranges within it stay.
    /// </remarks>
    /// <returns>The change; null when the start and the end of the bookmark lie at different depths of the paragraph.</returns>
    private static Action? BookmarkEditOf(WordSlotHandle handle, WordSlotFill fill, FillContext context)
    {
        if (handle.Elements is not [W.BookmarkStart start] || handle.BookmarkEnd is not { } end || fill.Text.Length is 0)
            return null;

        if (handle.Paragraphs.Count > 0)
            return ParagraphsEditOf(handle.Paragraphs, fill.Text.Split('\n'), context, keepsParagraphs: false);

        if (start.Parent is null || end.Parent != start.Parent || !start.ElementsAfter().Contains(end))
            return null;

        var between = start.ElementsAfter().TakeWhile(element => element != end).ToList();
        var paragraph = start.Ancestors<W.Paragraph>().FirstOrDefault();
        var sample = between.SelectMany(RunsOf).ToList();
        var look = sample.Count > 0
            ? WordSlotText.LookOf(sample, paragraph, context.PlaceholderStyleIds)
            : WordSlotText.LookOf(start.ElementsBefore().Reverse().SelectMany(RunsOf), paragraph, context.PlaceholderStyleIds);

        return () =>
        {
            foreach (var element in between.Where(element => !WordParagraphText.MarksRange(element)))
                element.Remove();

            start.InsertAfterSelf(WordSlotText.RunOf(fill.Text, look));
        };
    }

    /// <summary>
    /// Works out how to write lines into paragraphs, e.g., of a frame, a cell, or a bookmark around paragraphs.
    /// </summary>
    /// <returns>The change; null when there are no paragraphs or no text.</returns>
    private static Action? ParagraphsEditOf(IReadOnlyList<W.Paragraph> paragraphs, IReadOnlyList<string> lines, FillContext context, bool keepsParagraphs)
    {
        if (paragraphs.Count is 0 || lines is [{ Length: 0 }])
            return null;

        var look = WordSlotText.LookOf(paragraphs.SelectMany(paragraph => paragraph.OwnDescendants<W.Run>()), paragraphs[0], context.PlaceholderStyleIds);
        return () => WordParagraphText.Replace(paragraphs, lines, look, keepsParagraphs);
    }

    /// <summary>
    /// Works out how to fill a text box, without the copy in the older markup of shapes, which would still show the sample.
    /// </summary>
    /// <returns>The change; null when the text box has no paragraphs or the value no text.</returns>
    private static Action? TextBoxEditOf(WordSlotHandle handle, WordSlotFill fill, FillContext context)
    {
        if (handle.Elements is not [W.TextBoxContent box] || ParagraphsEditOf(box.Elements<W.Paragraph>().ToList(), fill.Text.Split('\n'), context, keepsParagraphs: false) is not { } edit)
            return null;

        var olderCopy = OlderCopyOfTextBox(box);
        return () =>
        {
            edit();
            RemoveOlderCopy(olderCopy);
        };
    }

    /// <summary>
    /// Returns the copy of the text box which holds an element in the older markup of shapes (VML), which Word writes
    /// for its versions before 2010, and which would still show what the text box held before.
    /// </summary>
    /// <param name="element">The content of a text box, or an element within it, e.g., a paragraph.</param>
    /// <returns>The copy; null when the element lies in no text box, or its text box has no such copy.</returns>
    private static AlternateContentFallback? OlderCopyOfTextBox(OpenXmlElement element)
    {
        if ((element as W.TextBoxContent ?? element.Ancestors<W.TextBoxContent>().FirstOrDefault()) is not { } box || box.Ancestors<AlternateContentFallback>().Any())
            return null;

        return box.Ancestors<AlternateContent>().FirstOrDefault()?.GetFirstChild<AlternateContentFallback>();
    }

    /// <summary>
    /// Removes the copy of a text box in the older markup of shapes, once, also when several changes in the text box ask for it.
    /// </summary>
    private static void RemoveOlderCopy(AlternateContentFallback? olderCopy)
    {
        if (olderCopy?.Parent is not null)
            olderCopy.Remove();
    }

    /// <summary>
    /// Works out how to fill the content controls of a slot, and the store they are bound to.
    /// </summary>
    /// <returns>The change; null when one of the controls cannot take the value.</returns>
    private static Action? ContentControlEditOf(WordSlotHandle handle, WordSlotFill fill, FillContext context)
    {
        var edits = new List<Action>();
        string? storedValue = null;
        foreach (var control in handle.Elements)
        {
            if (control.GetFirstChild<W.SdtProperties>() is not { } properties || ControlFillOf(properties, fill, context) is not { } controlFill || ContentOf(control) is not { } content)
                return null;

            var look = properties.GetFirstChild<W.ShowingPlaceholder>() is not null
                ? WordSlotText.LookOf(properties.GetFirstChild<W.RunProperties>(), context.PlaceholderStyleIds) ?? WordSlotText.LookOf(content.Descendants<W.Run>(), content.Descendants<W.Paragraph>().FirstOrDefault() ?? control.Ancestors<W.Paragraph>().FirstOrDefault(), context.PlaceholderStyleIds)
                : WordSlotText.LookOf(content.Descendants<W.Run>(), content.Descendants<W.Paragraph>().FirstOrDefault() ?? control.Ancestors<W.Paragraph>().FirstOrDefault(), context.PlaceholderStyleIds);

            if (controlFill.Font is { } font)
                look = InFont(look, font);

            storedValue ??= controlFill.StoredValue;
            edits.Add(() =>
            {
                controlFill.Also?.Invoke();
                properties.RemoveAllChildren<W.ShowingPlaceholder>();
                ReplaceContent(content, controlFill.Text, look);
                if (properties.GetFirstChild<W.TemporarySdt>() is not null)
                    Unwrap(control, content);
            });
        }

        var bindingEdit = BindingEditOf(handle.Elements, storedValue ?? fill.Text, context);
        return () =>
        {
            bindingEdit?.Invoke();
            foreach (var edit in edits)
                edit();
        };
    }

    /// <summary>
    /// Works out what a content control shows and stores for a value, by the kind of the control.
    /// </summary>
    /// <returns>What the control takes; null when it cannot take the value.</returns>
    private static ControlFill? ControlFillOf(W.SdtProperties properties, WordSlotFill fill, FillContext context)
    {
        if (properties.GetFirstChild<W14.SdtContentCheckBox>() is { } checkBox)
        {
            if (fill.IsChecked is not { } isChecked)
                return null;

            W14.CheckBoxSymbolType? state = isChecked ? checkBox.GetFirstChild<W14.CheckedState>() : checkBox.GetFirstChild<W14.UncheckedState>();
            var symbol = int.TryParse(state?.Val?.Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code) ? code : isChecked ? CHECKED_SYMBOL : UNCHECKED_SYMBOL;
            var font = state?.Font?.Value is { } stateFont && !string.IsNullOrWhiteSpace(stateFont) ? stateFont : null;
            return new ControlFill(char.ConvertFromUtf32(symbol), isChecked ? "true" : "false", () => SetChecked(checkBox, isChecked), font);
        }

        if (properties.GetFirstChild<W.SdtContentDate>() is { } dateControl)
        {
            if (fill.Date is not { } date)
                return new ControlFill(fill.Text, fill.Text, null);

            var text = dateControl.DateFormat?.Val?.Value is { Length: > 0 } picture ? WordDates.Write(date, picture, CultureOf(dateControl.LanguageId?.Val?.Value, context.Culture)) : fill.Text;
            var mappedAs = dateControl.SdtDateMappingType?.Val?.Value;
            var stored = mappedAs == W.DateFormatValues.Text ? text : date.ToDateTime(TimeOnly.MinValue).ToString(mappedAs == W.DateFormatValues.Date ? STORED_DATE : STORED_DATE_TIME, CultureInfo.InvariantCulture);
            return new ControlFill(text, stored, () => dateControl.FullDate = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        }

        if (properties.GetFirstChild<W.SdtContentDropDownList>() is { } dropDown)
        {
            if (ItemOf(dropDown.Elements<W.ListItem>(), fill.Text) is not { } item)
                return null;

            return new ControlFill(item.DisplayText?.Value ?? item.Value?.Value ?? fill.Text, item.Value?.Value ?? fill.Text, () => dropDown.LastValue = item.Value?.Value);
        }

        if (properties.GetFirstChild<W.SdtContentComboBox>() is { } comboBox)
        {
            var item = ItemOf(comboBox.Elements<W.ListItem>(), fill.Text);
            var text = item?.DisplayText?.Value ?? item?.Value?.Value ?? fill.Text;
            return new ControlFill(text, item?.Value?.Value ?? text, () => comboBox.LastValue = item?.Value?.Value ?? text);
        }

        // Text and rich text take the text of the value; a value of a check box has none:
        return fill.Text.Length > 0 ? new ControlFill(fill.Text, fill.Text, null) : null;
    }

    /// <summary>
    /// Works out how to write the store of bound content controls, or how to remove their binding when the store or
    /// its node is missing.
    /// </summary>
    /// <returns>The change; null when no control is bound.</returns>
    private static Action? BindingEditOf(IEnumerable<OpenXmlElement> controls, string value, FillContext context)
    {
        var bindings = controls.Select(control => control.GetFirstChild<W.SdtProperties>()?.GetFirstChild<W.DataBinding>()).OfType<W.DataBinding>().ToList();
        if (bindings.Count is 0)
            return null;

        var bound = WordBoundValue.Find(context.Stores, context.Document, bindings[0]);
        if (bound is not null)
            return () => bound.Write(value);

        return () =>
        {
            foreach (var binding in bindings)
                binding.Remove();
        };
    }

    /// <summary>
    /// Returns a look which shows its text in one font, as Word does with the symbol of a state of a check box.
    /// </summary>
    /// <remarks>
    /// The states of a check box may name different fonts, e.g., a check mark of Wingdings and an empty box of
    /// MS Gothic, and their symbols differ from font to font. Word therefore shows the symbol of the state in the
    /// font of the state for every script, without the fonts of the theme, which would win over it.
    /// </remarks>
    private static W.RunProperties InFont(W.RunProperties? look, string font)
    {
        var inFont = look?.CloneNode(true) as W.RunProperties ?? new W.RunProperties();
        inFont.RunFonts = new W.RunFonts { Ascii = font, HighAnsi = font, EastAsia = font, ComplexScript = font };
        return inFont;
    }

    /// <summary>
    /// Replaces what a content control shows with a text: the runs of a control within a paragraph, or the paragraphs
    /// of a control around paragraphs or a cell, of which the first one keeps its properties.
    /// </summary>
    /// <remarks>
    /// The marks of ranges within the control stay around the new text, e.g., a bookmark which REF fields in the headers
    /// repeat: those which start a range before it, those which end one after it.
    /// </remarks>
    private static void ReplaceContent(OpenXmlElement content, string text, W.RunProperties? look)
    {
        var marks = content.Descendants().Where(WordParagraphText.MarksRange).ToList();
        foreach (var mark in marks)
            mark.Remove();

        switch (content)
        {
            case W.SdtContentRun:
                content.RemoveAllChildren();
                content.Append(WordSlotText.RunOf(text, look));
                PutAround(content, marks);
                break;

            case W.SdtContentBlock:
                var paragraph = ParagraphOf(content.Elements<W.Paragraph>().FirstOrDefault(), text, look);
                content.RemoveAllChildren();
                content.Append(paragraph);
                PutAround(paragraph, marks);
                break;

            case W.SdtContentCell when content.GetFirstChild<W.TableCell>() is { } cell:
                var cellParagraph = ParagraphOf(cell.Elements<W.Paragraph>().FirstOrDefault(), text, look);
                foreach (var child in cell.ChildElements.Where(child => child is not W.TableCellProperties).ToList())
                    child.Remove();

                cell.Append(cellParagraph);
                PutAround(cellParagraph, marks);
                break;
        }
    }

    /// <summary>
    /// Puts marks of ranges around what an element holds: those which start a range before it, after the properties of
    /// a paragraph, and those which end one after it, each in their order.
    /// </summary>
    private static void PutAround(OpenXmlElement element, IReadOnlyList<OpenXmlElement> marks)
    {
        OpenXmlElement? lastStart = element.FirstChild is W.ParagraphProperties properties ? properties : null;
        foreach (var mark in marks)
        {
            if (WordParagraphText.EndsRange(mark))
                element.Append(mark);
            else
                lastStart = lastStart?.InsertAfterSelf(mark) ?? element.PrependChild(mark);
        }
    }

    /// <summary>
    /// Returns the names of the bookmarks which lie wholly within the content of content controls.
    /// </summary>
    private static IEnumerable<string> BookmarksWithin(IEnumerable<OpenXmlElement> controls) => controls
        .Select(ContentOf)
        .OfType<OpenXmlElement>()
        .SelectMany(content =>
        {
            var ends = content.Descendants<W.BookmarkEnd>().Select(end => end.Id?.Value).OfType<string>().ToHashSet(StringComparer.Ordinal);
            return content.Descendants<W.BookmarkStart>().Where(start => start.Id?.Value is { } id && ends.Contains(id)).Select(start => start.Name?.Value);
        })
        .OfType<string>();

    /// <summary>
    /// Returns a paragraph with a text, with the properties of the paragraph it replaces.
    /// </summary>
    private static W.Paragraph ParagraphOf(W.Paragraph? replaced, string text, W.RunProperties? look)
    {
        var paragraph = new W.Paragraph();
        if (replaced?.ParagraphProperties is { } properties)
            paragraph.Append(properties.CloneNode(true));

        paragraph.Append(WordSlotText.RunOf(text, look));
        return paragraph;
    }

    /// <summary>
    /// Replaces a temporary content control with its content, as Word does once somebody edits it.
    /// </summary>
    private static void Unwrap(OpenXmlElement control, OpenXmlElement content)
    {
        foreach (var child in content.ChildElements.ToList())
        {
            child.Remove();
            control.InsertBeforeSelf(child);
        }

        control.Remove();
    }

    private static OpenXmlElement? ContentOf(OpenXmlElement control) => control switch
    {
        W.SdtRun run => run.SdtContentRun,
        W.SdtBlock block => block.SdtContentBlock,
        W.SdtCell cell => cell.SdtContentCell,

        _ => null,
    };

    private static IEnumerable<W.Run> RunsOf(OpenXmlElement element) => element is W.Run run ? [run] : element.OwnDescendants<W.Run>();

    private static W.ListItem? ItemOf(IEnumerable<W.ListItem> items, string choice) => items.FirstOrDefault(item => WordTemplateOutlineReader.ChoiceOf(item.DisplayText?.Value ?? item.Value?.Value ?? string.Empty) == choice);

    private static CultureInfo CultureOf(string? languageTag, CultureInfo fallback)
    {
        if (string.IsNullOrWhiteSpace(languageTag))
            return fallback;

        try
        {
            return CultureInfo.GetCultureInfo(languageTag);
        }
        catch (CultureNotFoundException)
        {
            // A tag which this system does not know writes the date in the language of the template:
            return fallback;
        }
    }

    private static void SetChecked(W.CheckBox checkBox, bool isChecked)
    {
        checkBox.RemoveAllChildren<W.Checked>();
        checkBox.Append(new W.Checked { Val = isChecked });
    }

    private static void SetChecked(W14.SdtContentCheckBox checkBox, bool isChecked)
    {
        checkBox.RemoveAllChildren<W14.Checked>();
        checkBox.PrependChild(new W14.Checked { Val = isChecked ? W14.OnOffValues.One : W14.OnOffValues.Zero });
    }

    private static void SetSelection(W.DropDownListFormField dropDown, int index)
    {
        dropDown.RemoveAllChildren<W.DropDownListSelection>();
        dropDown.PrependChild(new W.DropDownListSelection { Val = index });
    }

    /// <summary>
    /// Makes a value the default text of a text form field, so that Word keeps it when it resets the fields of a form.
    /// </summary>
    private static void SetDefault(W.TextInput input, string text)
    {
        input.RemoveAllChildren<W.DefaultTextBoxFormFieldString>();
        input.InsertBeforeFirst(new W.DefaultTextBoxFormFieldString { Val = text }, element => element is W.MaxLength or W.Format);
    }

    /// <summary>
    /// What fills the slots of a template need in common, among them one copy of each store which values go into.
    /// </summary>
    private sealed record FillContext(WordprocessingDocument Document, WordStores Stores, IReadOnlySet<string> PlaceholderStyleIds, CultureInfo Culture, WordRunningHeads RunningHeads);

    /// <summary>
    /// What a content control shows and stores for a value, and what else changes in its properties.
    /// </summary>
    /// <param name="Text">The text the control shows.</param>
    /// <param name="StoredValue">The value a store which the control is bound to takes.</param>
    /// <param name="Also">What else changes in the properties of the control; null for nothing.</param>
    /// <param name="Font">The font in which the control shows its text, e.g., the one a state of a check box names for
    /// its symbol; null for the font of its sample.</param>
    private sealed record ControlFill(string Text, string StoredValue, Action? Also, string? Font = null);
}