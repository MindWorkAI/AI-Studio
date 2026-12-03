using System.Globalization;

using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tools.Word;

/// <summary>
/// Plans how an export fills a prepared Word template without the AI task, e.g., when the task is switched off, no
/// model may see the content, or the model gave no usable answer.
/// </summary>
/// <remarks>
/// Without a model, AI Studio knows only where the whole content goes: into the placeholder <c>{{content}}</c>, or
/// else into the first placeholder of the body which takes blocks, outside a text box when there is one, since a text
/// box rarely holds the room of a whole answer. The date of the document is today, and a table of contents is made
/// as always. Every other placeholder stays unfilled, as the setting UnfilledFields says, also the fields of rows which
/// repeat. A template without a placeholder which takes the content gets no plan, so that the content replaces its
/// body as without placeholders, rather than going nowhere.
/// </remarks>
internal static class WordPlaceholderFallback
{
    private const string CONTENT_NAME = "content";
    private const string DATE_NAME = "date";

    /// <summary>
    /// Plans the filling of a prepared template without the AI task.
    /// </summary>
    /// <param name="layout">Where the placeholders of the template can take what an export brings.</param>
    /// <param name="contentBlocks">How many blocks the content has.</param>
    /// <param name="today">The date of today.</param>
    /// <param name="culture">The culture of the language of the template, for the date.</param>
    /// <returns>The plan; null when no placeholder takes the content.</returns>
    public static WordFillPlan? PlanOf(WordPlaceholderLayout layout, int contentBlocks, DateOnly today, CultureInfo culture)
    {
        var contentGroups = layout.Placeholders.Where(group => group.Placeholder.Kind is TemplatePlaceholderKind.CONTENT).ToList();
        var target = contentGroups.FirstOrDefault(group => group.Placeholder.Name == CONTENT_NAME)
                     ?? contentGroups.FirstOrDefault(group => !layout.SlotsInTextBoxes.Contains(group.SlotIds[0]))
                     ?? contentGroups.FirstOrDefault();

        if (target is null)
            return null;

        var slots = new Dictionary<string, WordSlotFill>(StringComparer.Ordinal)
        {
            [target.SlotIds[0]] = new(string.Empty, null, null, [..Enumerable.Range(0, contentBlocks).Select(WordBlockReference.OfContent)]),
        };

        if (layout.Placeholders.FirstOrDefault(group => group.Placeholder.Name == DATE_NAME) is { } date)
            foreach (var slotId in date.SlotIds)
                slots[slotId] = new WordSlotFill(WordDates.LongDateOf(today, culture), null, today, []);

        var generated = layout.Placeholders.Where(group => group.Placeholder.Kind is TemplatePlaceholderKind.GENERATED).SelectMany(group => group.SlotIds).ToList();
        var unfilled = layout.Placeholders
            .Where(group => group.Placeholder.Kind is not TemplatePlaceholderKind.GENERATED)
            .SelectMany(group => group.SlotIds)
            .Concat(layout.Rows.SelectMany(row => row.Fields.SelectMany(field => field.SlotIds)))
            .Where(slotId => !slots.ContainsKey(slotId))
            .ToList();

        return new WordFillPlan(slots, new Dictionary<string, WordRegionFill>(), unfilled, []) { Generated = generated };
    }
}