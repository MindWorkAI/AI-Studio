using AIStudio.Settings.DataModel;
using AIStudio.Tools.TemplatePlaceholders;

using DocumentFormat.OpenXml;

using W = DocumentFormat.OpenXml.Wordprocessing;

namespace AIStudio.Tools.Word;

internal static partial class WordTemplateFiller
{
    /// <summary>
    /// The type of a slot of a placeholder which takes a list, see WordTemplateOutlineReader.
    /// </summary>
    private static readonly string LIST_TYPE = TemplatePlaceholderKind.LIST.ToString().ToLowerInvariant();

    /// <summary>
    /// Works out how the placeholders of AI Studio change: a table of contents where a template asks for one, and the
    /// values, fields, and unfilled placeholders of each paragraph together.
    /// </summary>
    /// <remarks>
    /// A placeholder which takes blocks of the content goes with the regions instead. The placeholders of a paragraph
    /// change from the last to the first, so that replacing one moves none of those before it, see ReplacePlaceholders;
    /// a field within a sentence counts among them, see WordGeneratedPlaceholders. A text box whose placeholders change
    /// loses its copy in the older markup of shapes, which would still show them. A paragraph whose placeholders no
    /// longer fit what the template had stays as it is, and the placeholders whose value or field it lacks then go into
    /// unwritten, while the edits run.
    /// </remarks>
    private static IEnumerable<Action> PlaceholderEditsOf(WordTemplateMap map, WordFillPlan plan, UnfilledFieldsBehavior unfilledFields, FillContext context, List<string> unwritten)
    {
        var unfilled = plan.Unfilled.ToHashSet(StringComparer.Ordinal);
        var generated = plan.Generated.ToHashSet(StringComparer.Ordinal);
        var handles = map.Slots.Values.Where(handle => handle is { Slot.Kind: WordSlotKind.PLACEHOLDER, Marker: not null, Elements: [W.Paragraph] }).ToList();
        foreach (var handle in handles.Where(handle => generated.Contains(handle.Slot.Id) && TakesParagraphs(handle)))
        {
            var paragraph = (W.Paragraph)handle.Elements[0];
            yield return () => WordTableOfContents.Replace(paragraph);
        }

        foreach (var ofParagraph in handles.Where(handle => !generated.Contains(handle.Slot.Id) || !TakesParagraphs(handle)).GroupBy(handle => handle.Elements[0]))
        {
            var ordered = ofParagraph.OrderBy(handle => handle.Marker!.Value.Start).ToList();
            var changes = new List<PlaceholderChange>();
            for (var index = 0; index < ordered.Count; index++)
            {
                var handle = ordered[index];
                if (generated.Contains(handle.Slot.Id))
                    changes.Add(new PlaceholderChange(index, null, handle.Marker!.Value.Placeholder));
                else if (plan.Slots.TryGetValue(handle.Slot.Id, out var fill))
                {
                    if (fill.Blocks.Count is 0)
                        changes.Add(new PlaceholderChange(index, TextOf(handle, fill)));
                }
                else if (unfilled.Contains(handle.Slot.Id))
                    changes.Add(new PlaceholderChange(index, null));
            }

            if (changes.Count is 0)
                continue;

            var paragraph = (W.Paragraph)ofParagraph.Key;
            var count = ordered.Count;
            var olderCopy = OlderCopyOfTextBox(paragraph);
            var controls = ControlsAround(paragraph);
            var valueIds = changes.Where(change => change.Text is not null || change.Field is not null).Select(change => ordered[change.Index].Slot.Id).ToList();
            yield return () =>
            {
                switch (ReplacePlaceholders(paragraph, count, changes, unfilledFields, context))
                {
                    case true:
                        RemoveOlderCopy(olderCopy);
                        ShowTheirContent(controls);
                        break;

                    case null:
                        unwritten.AddRange(valueIds);
                        break;
                }
            };
        }
    }

    /// <summary>
    /// Returns the properties of the content controls around an element, from the nearest one outward.
    /// </summary>
    private static List<W.SdtProperties> ControlsAround(OpenXmlElement element) => element.Ancestors()
        .Where(ancestor => ancestor is W.SdtBlock or W.SdtRun or W.SdtCell or W.SdtRow)
        .Select(control => control.GetFirstChild<W.SdtProperties>())
        .OfType<W.SdtProperties>()
        .ToList();

    /// <summary>
    /// Lets content controls show their content rather than their placeholder text.
    /// </summary>
    /// <remarks>
    /// An author may write a placeholder of AI Studio as the placeholder text of a control, e.g., <c>{{content}}</c>.
    /// Once it took its value, Word would still show that value in gray, as a placeholder text, and replace it as a whole
    /// as soon as somebody types into the control.
    /// </remarks>
    private static void ShowTheirContent(List<W.SdtProperties> controls) => controls.ForEach(properties => properties.RemoveAllChildren<W.ShowingPlaceholder>());

    /// <summary>
    /// Whether a placeholder becomes paragraphs of its own, e.g., a table of contents.
    /// </summary>
    private static bool TakesParagraphs(WordSlotHandle handle) => handle.Marker?.Placeholder is { } placeholder && WordGeneratedPlaceholders.TakesParagraphs(placeholder);

    /// <summary>
    /// Returns the text which a placeholder shows: a list within a sentence separated by commas, alone in its
    /// paragraph one entry per line, and every other value as it is.
    /// </summary>
    private static string TextOf(WordSlotHandle handle, WordSlotFill fill) => ShownTextOf(fill.Text, handle.Slot.Type == LIST_TYPE, handle.Slot.IsAlone);

    /// <summary>
    /// Returns the text which a value shows: a list within a sentence separated by commas, alone in its paragraph one
    /// entry per line, and every other value as it is.
    /// </summary>
    private static string ShownTextOf(string text, bool isList, bool isAlone) => isList && !isAlone ? string.Join(", ", text.Split('\n')) : text;

    /// <summary>
    /// Replaces the placeholders of a paragraph, from the last to the first.
    /// </summary>
    /// <remarks>
    /// The paragraph is read again, since another change may have moved its text, e.g., the value of a bookmark in it.
    /// Its placeholders keep their order, so the index of each change tells its placeholder; when their number differs
    /// from the one the template had, the paragraph stays as it is. A value or a field takes the look of the run where
    /// its placeholder starts. An unfilled placeholder stays, goes, or stays marked in yellow, as unfilledFields says.
    /// </remarks>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="count">How many placeholders the paragraph had when the template was read.</param>
    /// <param name="changes">The changes, each with the index of its placeholder in the paragraph.</param>
    /// <param name="unfilledFields">What becomes of an unfilled placeholder.</param>
    /// <param name="context">What the fills share.</param>
    /// <returns>Whether the paragraph changed; null when its placeholders no longer fit, so that it stays as it is.</returns>
    private static bool? ReplacePlaceholders(W.Paragraph paragraph, int count, List<PlaceholderChange> changes, UnfilledFieldsBehavior unfilledFields, FillContext context)
    {
        var text = WordRunText.Of(paragraph);
        var markers = PlaceholderMarkers.Find(text.Text);
        if (markers.Count != count)
            return null;

        // The text stays valid for the placeholders before each one replaced, since their runs keep their places:
        var hasChanged = false;
        foreach (var change in changes.OrderByDescending(change => change.Index))
        {
            if (change is { Text: null, Field: null } && unfilledFields is UnfilledFieldsBehavior.KEEP_SAMPLE)
                continue;

            var marker = markers[change.Index];
            var markerText = text.Text.Substring(marker.Start, marker.Length);
            WordRunText.Replace(text, marker.Start, marker.Length, run => RunsOf(change, markerText, run, unfilledFields, paragraph, context));
            hasChanged = true;
        }

        return hasChanged;
    }

    /// <summary>
    /// Returns the runs which take the place of a placeholder: its value or its field, or for an unfilled one nothing or
    /// the placeholder marked in yellow, all in the look of the run where it starts.
    /// </summary>
    private static List<W.Run> RunsOf(PlaceholderChange change, string markerText, W.Run run, UnfilledFieldsBehavior unfilledFields, W.Paragraph paragraph, FillContext context)
    {
        var look = WordSlotText.LookOf([run], paragraph, context.PlaceholderStyleIds);
        if (change.Field is { } field)
            return WordGeneratedPlaceholders.FieldRunsOf(field, look, context.RunningHeads);

        if (change.Text is { } value)
            return [WordSlotText.RunOf(value, look)];

        if (unfilledFields is UnfilledFieldsBehavior.CLEAR)
            return [];

        var marked = WordSlotText.RunOf(markerText, look);
        Highlight(marked);
        return [marked];
    }

    /// <summary>
    /// A change of a placeholder of a paragraph.
    /// </summary>
    /// <param name="Index">The index of the placeholder among those of its paragraph, in their order.</param>
    /// <param name="Text">The value; null for a placeholder which stays unfilled or becomes a field.</param>
    /// <param name="Field">The placeholder which AI Studio makes as a field within the sentence; null for any other.</param>
    private sealed record PlaceholderChange(int Index, string? Text, TemplatePlaceholder? Field = null);
}