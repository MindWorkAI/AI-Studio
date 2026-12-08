using System.Globalization;

using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

/// <summary>
/// Changes what fields of a Word document show: their stored result, or the field as a whole, which then becomes text.
/// </summary>
/// <remarks>
/// Only a field whose runs share one parent is changed, so that a change cannot break the nesting of the document.
/// Marks of ranges within it, e.g., bookmarks and comments, stay where they are.
/// </remarks>
internal static class WordFieldResults
{
    /// <summary>
    /// Works out how to replace the stored result of a field, which Word shows until it updates the field.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="text">The new result.</param>
    /// <param name="placeholderStyleIds">The IDs of the styles of placeholder text, see WordSlotText.PlaceholderStyleIdsOf.</param>
    /// <returns>The change; null when the runs of the field span several parents.</returns>
    public static Action? ResultEditOf(WordField field, string text, IReadOnlySet<string> placeholderStyleIds)
    {
        if (field.Simple is { } simple)
        {
            var simpleLook = WordSlotText.LookOf(simple.OwnDescendants<W.Run>(), field.Paragraph, placeholderStyleIds);
            return () =>
            {
                foreach (var child in simple.ChildElements.Where(child => child is not W.FieldData && !WordParagraphText.MarksRange(child)).ToList())
                    child.Remove();

                simple.Append(WordSlotText.RunOf(text, simpleLook));
            };
        }

        if (ResultOf(field) is not { } result)
            return null;

        var end = field.End!;
        var look = WordSlotText.LookOf(result.SelectMany(RunsOf).Append(field.Begin!), field.Paragraph, placeholderStyleIds);
        return () =>
        {
            foreach (var element in result.Where(element => !WordParagraphText.MarksRange(element)))
                element.Remove();

            var separator = field.Separate ?? end.InsertBeforeSelf(new W.Run(new W.FieldChar { FieldCharType = W.FieldCharValues.Separate }));
            separator.InsertAfterSelf(WordSlotText.RunOf(text, look));
        };
    }

    /// <summary>
    /// Works out how to replace a field as a whole with text, e.g., a FILLIN field, which would ask for its value again.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="text">The text; empty to remove the field.</param>
    /// <param name="placeholderStyleIds">The IDs of the styles of placeholder text, see WordSlotText.PlaceholderStyleIdsOf.</param>
    /// <returns>The change; null when the runs of the field span several parents.</returns>
    public static Action? ResolveEditOf(WordField field, string text, IReadOnlySet<string> placeholderStyleIds)
    {
        if (field.Simple is { } simple)
        {
            var simpleLook = WordSlotText.LookOf(simple.OwnDescendants<W.Run>(), field.Paragraph, placeholderStyleIds);
            return () =>
            {
                foreach (var marker in simple.ChildElements.Where(WordParagraphText.MarksRange).ToList())
                {
                    marker.Remove();
                    simple.InsertBeforeSelf(marker);
                }

                if (text.Length > 0)
                    simple.InsertBeforeSelf(WordSlotText.RunOf(text, simpleLook));

                simple.Remove();
            };
        }

        if (field.Begin is not { } begin || field.End is not { } end || begin.Parent != end.Parent || ResultOf(field) is not { } result)
            return null;

        var elements = begin.ElementsAfter().TakeWhile(element => element != end).Prepend(begin).Append(end).ToList();
        var look = WordSlotText.LookOf(result.SelectMany(RunsOf).Append(begin), field.Paragraph, placeholderStyleIds);
        return () =>
        {
            if (text.Length > 0)
                begin.InsertBeforeSelf(WordSlotText.RunOf(text, look));

            foreach (var element in elements.Where(element => !WordParagraphText.MarksRange(element)))
                element.Remove();
        };
    }

    /// <summary>
    /// Works out how to replace a field with the result it shows, whose runs stay as they are, e.g., a REF field whose
    /// bookmark now marks far more than the field should repeat.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns>The change; null when the runs of the field span several parents.</returns>
    public static Action? KeepResultEditOf(WordField field)
    {
        if (field.Simple is { } simple)
        {
            return () =>
            {
                foreach (var child in simple.ChildElements.Where(child => child is not W.FieldData).ToList())
                {
                    child.Remove();
                    simple.InsertBeforeSelf(child);
                }

                simple.Remove();
            };
        }

        if (field.Begin is not { } begin || field.End is not { } end || begin.Parent != end.Parent || ResultOf(field) is null)
            return null;

        // Everything up to the separator, or without one up to the end, is the instruction:
        var resultStart = field.Separate ?? end;
        var instruction = begin.ElementsAfter().TakeWhile(element => element != resultStart).Prepend(begin).ToList();
        return () =>
        {
            foreach (var element in instruction.Where(element => !WordParagraphText.MarksRange(element)))
                element.Remove();

            field.Separate?.Remove();
            end.Remove();
        };
    }

    /// <summary>
    /// Returns the runs which a field shows: those of its stored result, or of a field without a separator, all of them.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns>The runs, in their order; empty when the runs of the field span several parents.</returns>
    public static IEnumerable<W.Run> ShownRunsOf(WordField field)
    {
        if (field.Simple is { } simple)
            return simple.OwnDescendants<W.Run>();

        if (field.Separate is null && field.Begin is { } begin && field.End is { } end && begin.Parent == end.Parent)
            return begin.ElementsAfter().TakeWhile(element => element != end).Prepend(begin).Append(end).SelectMany(RunsOf);

        return ResultOf(field)?.SelectMany(RunsOf) ?? [];
    }

    /// <summary>
    /// Writes a text as the switch <c>\*</c> of a field says, e.g., <c>\* Upper</c>; the switch MERGEFORMAT changes nothing.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="instruction">The instruction of the field.</param>
    /// <param name="culture">The culture of the language of the text.</param>
    /// <returns>The text.</returns>
    public static string Formatted(string text, string instruction, CultureInfo culture)
    {
        var tokens = WordFieldInstruction.TokensOf(instruction);
        for (var index = 0; index + 1 < tokens.Count; index++)
        {
            if (tokens[index] is not "\\*")
                continue;

            text = tokens[index + 1].ToUpperInvariant() switch
            {
                "UPPER" => culture.TextInfo.ToUpper(text),
                "LOWER" => culture.TextInfo.ToLower(text),
                "CAPS" => string.Join(' ', text.Split(' ').Select(word => Capitalized(word, culture))),
                "FIRSTCAP" => Capitalized(text, culture),

                _ => text,
            };
        }

        return text;
    }

    /// <summary>
    /// Returns the elements of the stored result of a field of runs, between its separator and its end.
    /// </summary>
    /// <returns>The elements; null when the runs of the field span several parents.</returns>
    private static List<OpenXmlElement>? ResultOf(WordField field)
    {
        if (field.Begin is null || field.End is not { } end || end.Parent is not { } parent)
            return null;

        if (field.Separate is not { } separate)
            return field.Begin.Parent == parent ? [] : null;

        if (separate.Parent != parent || !separate.ElementsAfter().Contains(end))
            return null;

        return separate.ElementsAfter().TakeWhile(element => element != end).ToList();
    }

    private static string Capitalized(string word, CultureInfo culture) => word.Length is 0 ? word : $"{culture.TextInfo.ToUpper(word[..1])}{word[1..]}";

    private static IEnumerable<W.Run> RunsOf(OpenXmlElement element) => element is W.Run run ? [run] : element.OwnDescendants<W.Run>();
}