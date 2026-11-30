using System.Globalization;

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
/// starts again with a new skeleton of the template.
/// </remarks>
internal static class WordTemplateFiller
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
    /// Fills the slots of a template with the values of a plan.
    /// </summary>
    /// <param name="document">The template, opened for editing.</param>
    /// <param name="map">Where the slots lie in this document, read from it before any change.</param>
    /// <param name="plan">What goes into the slots.</param>
    /// <param name="culture">The culture of the language of the template, for dates of places which state no language of their own.</param>
    /// <returns>The IDs of the slots of the plan which stay as they are, because the template marks them in a way the filler cannot fill.</returns>
    public static IReadOnlyList<string> FillSlots(WordprocessingDocument document, WordTemplateMap map, WordFillPlan plan, CultureInfo culture)
    {
        var mainPart = document.MainDocumentPart ?? throw new InvalidOperationException("The Word template has no main document part.");
        var context = new FillContext(document, WordSlotText.PlaceholderStyleIdsOf(mainPart), culture);
        var edits = new List<Action>();
        var unsupported = new List<string>();
        foreach (var (id, handle) in map.Slots)
        {
            // A slot which takes blocks of the content is filled together with the regions:
            if (!plan.Slots.TryGetValue(id, out var fill) || fill.Blocks.Count > 0)
                continue;

            var edit = handle.Slot.Kind switch
            {
                WordSlotKind.FORM_FIELD => FormFieldEditOf(handle, fill, context),
                WordSlotKind.CONTENT_CONTROL => ContentControlEditOf(handle, fill, context),
                WordSlotKind.BOOKMARK => BookmarkEditOf(handle, fill, context),
                WordSlotKind.FRAME => ParagraphsEditOf(handle.Paragraphs, fill.Text.Split('\n'), context, keepsParagraphs: true),
                WordSlotKind.TABLE_CELL => ParagraphsEditOf(handle.Paragraphs, fill.Text.Split('\n'), context, keepsParagraphs: false),
                WordSlotKind.TEXT_BOX => TextBoxEditOf(handle, fill, context),
                WordSlotKind.PARAGRAPH => ParagraphsEditOf(handle.Paragraphs, [fill.Text], context, keepsParagraphs: true),

                _ => null,
            };

            if (edit is null)
                unsupported.Add(id);
            else
                edits.Add(edit);
        }

        foreach (var edit in edits)
            edit();

        return unsupported;
    }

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
        var isDate = input?.GetFirstChild<W.TextBoxFormFieldType>()?.Val?.Value == W.TextBoxFormFieldValues.Date;
        var text = isDate && fill.Date is { } date && input?.GetFirstChild<W.Format>()?.Val?.Value is { Length: > 0 } picture
            ? WordDates.Write(date, picture, context.Culture)
            : fill.Text;

        var replaceResult = ResultEditOf(field, text, context);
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

        var olderCopy = box.Ancestors<AlternateContent>().FirstOrDefault()?.GetFirstChild<AlternateContentFallback>();
        return () =>
        {
            edit();
            olderCopy?.Remove();
        };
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

            var hex = isChecked ? checkBox.GetFirstChild<W14.CheckedState>()?.Val?.Value : checkBox.GetFirstChild<W14.UncheckedState>()?.Val?.Value;
            var symbol = int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code) ? code : isChecked ? CHECKED_SYMBOL : UNCHECKED_SYMBOL;
            return new ControlFill(char.ConvertFromUtf32(symbol), isChecked ? "true" : "false", () => SetChecked(checkBox, isChecked));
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

        var bound = WordBoundValue.Find(context.Document, bindings[0]);
        if (bound is not null)
            return () => bound.Write(value);

        return () =>
        {
            foreach (var binding in bindings)
                binding.Remove();
        };
    }

    /// <summary>
    /// Works out how to replace the result of a field of runs, e.g., the text of a form field.
    /// </summary>
    /// <remarks>
    /// Only a result whose runs share the parent of the end of the field is replaced, so that the change cannot
    /// break the nesting of the document. Bookmarks, comments, and permissions within the result stay where they are.
    /// </remarks>
    /// <returns>The change; null when the field has no runs, or its result spans several parents.</returns>
    private static Action? ResultEditOf(WordField field, string text, FillContext context)
    {
        if (field.Begin is not { } begin || field.End is not { } end || end.Parent is not { } parent)
            return null;

        if (field.Separate is { } separate && separate.Parent != parent)
            return null;

        var result = field.Separate?.ElementsAfter().TakeWhile(element => element != end).ToList() ?? [];
        if (field.Separate is not null && result.Count > 0 && result[^1].NextSibling() != end)
            return null;

        var look = WordSlotText.LookOf(result.SelectMany(RunsOf).Append(begin), field.Paragraph, context.PlaceholderStyleIds);
        return () =>
        {
            foreach (var element in result.Where(element => element is not (W.BookmarkStart or W.BookmarkEnd or W.CommentRangeStart or W.CommentRangeEnd or W.PermStart or W.PermEnd)))
                element.Remove();

            var separator = field.Separate ?? end.InsertBeforeSelf(new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.Separate }));
            separator.InsertAfterSelf(WordSlotText.RunOf(text, look));
        };
    }

    /// <summary>
    /// Replaces what a content control shows with a text: the runs of a control within a paragraph, or the paragraphs
    /// of a control around paragraphs or a cell, of which the first one keeps its properties.
    /// </summary>
    private static void ReplaceContent(OpenXmlElement content, string text, W.RunProperties? look)
    {
        switch (content)
        {
            case W.SdtContentRun:
                content.RemoveAllChildren();
                content.Append(WordSlotText.RunOf(text, look));
                break;

            case W.SdtContentBlock:
                var paragraph = ParagraphOf(content.Elements<W.Paragraph>().FirstOrDefault(), text, look);
                content.RemoveAllChildren();
                content.Append(paragraph);
                break;

            case W.SdtContentCell when content.GetFirstChild<W.TableCell>() is { } cell:
                var cellParagraph = ParagraphOf(cell.Elements<W.Paragraph>().FirstOrDefault(), text, look);
                foreach (var child in cell.ChildElements.Where(child => child is not W.TableCellProperties).ToList())
                    child.Remove();

                cell.Append(cellParagraph);
                break;
        }
    }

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
    /// What fills the slots of a template need in common.
    /// </summary>
    private sealed record FillContext(WordprocessingDocument Document, IReadOnlySet<string> PlaceholderStyleIds, CultureInfo Culture);

    /// <summary>
    /// What a content control shows and stores for a value, and what else changes in its properties.
    /// </summary>
    private sealed record ControlFill(string Text, string StoredValue, Action? Also);
}