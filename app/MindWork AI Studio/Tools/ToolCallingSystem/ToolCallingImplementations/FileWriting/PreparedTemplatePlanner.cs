using System.Globalization;

using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.Chat;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Works out what goes where in a prepared template from the arguments of a call, without another model.
/// </summary>
/// <remarks>
/// In an export, an AI task decides which part of the text a placeholder takes. A tool needs none: the model which
/// calls it knows the placeholders from Describe Document Template and passes the values itself. They become the same
/// answer which that AI task would give, and DocumentTemplateFillingChecker checks it by the same rules, so a date or a
/// number of the wrong form ends here as well.<br/><br/>
///
/// What the model got wrong about the template itself, e.g., an unknown name, is refused before, with the names there are.
/// What is merely missing is no reason to refuse the call: the document comes about, and the issues tell what it lacks.
/// </remarks>
/// <param name="templateName">The name of the template, as the model knows it.</param>
/// <param name="outline">The outline of the template.</param>
/// <param name="structure">What its placeholders mean, see PlaceholderStructure.</param>
/// <param name="logger">Where to report why a text cannot be read.</param>
internal sealed class PreparedTemplatePlanner(string templateName, WordTemplateOutline outline, DocumentStructure structure, ILogger logger)
{
    /// <summary>
    /// The placeholder which gets the date of today when the call names none, as in an export without the AI task, see WordPlaceholderFallback.
    /// </summary>
    private const string DATE_NAME = "date";

    /// <summary>
    /// Works out what goes where.
    /// </summary>
    /// <param name="content">The text of the document, which goes into the placeholder of the same name.</param>
    /// <param name="input">What the call passed for the other placeholders.</param>
    /// <param name="disclosure">The notice that AI generated the content; empty for none.</param>
    /// <param name="today">The date of today.</param>
    /// <param name="culture">The culture of the user, for the dates of a template which states no language.</param>
    /// <exception cref="ToolExecutionBlockedException">The template does not take what the call passed.</exception>
    public PlannedTemplate PlanOf(string content, DocumentTemplateInput input, string disclosure, DateOnly today, CultureInfo culture)
    {
        var parts = new MarkdownParts(templateName, logger);
        var values = new List<FilledSlotAnswer>();
        if (!string.IsNullOrWhiteSpace(content))
        {
            var placeholder = Find(structure.Placeholders, CreateDocumentTool.CONTENT_ARGUMENT) ?? throw DocumentTemplateRefusals.NoPlaceForTheContent(templateName, structure);
            values.Add(AnswerOf(placeholder, content, parts));
        }

        values.AddRange(this.ValuesOf(input.Placeholders, parts));
        var usesToday = Find(structure.Placeholders, DATE_NAME) is not null && !values.Any(value => value.Slot == DATE_NAME && !string.IsNullOrWhiteSpace(value.Value));
        if (usesToday)
        {
            values.RemoveAll(value => value.Slot == DATE_NAME);
            values.Add(new FilledSlotAnswer { Slot = DATE_NAME, Value = today.ToString(DocumentTemplateFillingChecker.ISO_DATE, CultureInfo.InvariantCulture) });
        }

        var collections = this.CollectionsOf(input.Rows, parts);
        var answer = new DocumentTemplateFillingAnswer { Values = values, Collections = [..collections] };
        var joined = parts.Join(disclosure);
        var request = new DocumentTemplateFillingRequest(outline, structure, joined.Texts, today, culture, ChatRestrictions.NONE, MayRewrite: false);
        var result = DocumentTemplateFillingChecker.Check(answer, request);
        return result.Plan is { } plan
            ? new(parts.Markdown, joined, plan, DocumentTemplateFillingChecker.CultureOf(request), this.IssuesOf(plan, collections, usesToday))
            : throw DocumentTemplateRefusals.DoesNotFit(templateName, result.Reason);
    }

    private IEnumerable<FilledSlotAnswer> ValuesOf(IReadOnlyList<NamedArgumentValue> placeholders, MarkdownParts parts)
    {
        var filled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in placeholders)
        {
            if (Find(structure.Placeholders, name) is not { } placeholder)
                throw this.FindField(name) is { } field ? DocumentTemplateRefusals.PlaceholderOfRow(field.Name) : DocumentTemplateRefusals.UnknownPlaceholder(templateName, name, structure);

            if (placeholder.IsGenerated)
                throw DocumentTemplateRefusals.GeneratedPlaceholder(placeholder.Name);

            if (placeholder.Name is CreateDocumentTool.CONTENT_ARGUMENT)
                throw DocumentTemplateRefusals.ContentAsPlaceholder();

            if (!filled.Add(placeholder.Name))
                throw DocumentTemplateRefusals.FilledTwice(placeholder.Name, row: null);

            yield return AnswerOf(placeholder, value, parts);
        }
    }

    /// <summary>
    /// Sorts the rows of the call into the kinds of entries of the template, each with its rows in their order.
    /// </summary>
    /// <returns>An answer for every kind of entry, also for one without a row, whose pattern row then goes.</returns>
    private List<FilledCollectionAnswer> CollectionsOf(IReadOnlyList<IReadOnlyList<NamedArgumentValue>> rows, MarkdownParts parts)
    {
        var entries = structure.Collections.ToDictionary(collection => collection.Id, _ => new List<FilledEntryAnswer?>(), StringComparer.Ordinal);
        for (var index = 0; index < rows.Count; index++)
        {
            var number = index + 1;
            var filled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var values = new List<FilledSlotAnswer?>();
            string? kind = null;
            foreach (var (name, value) in rows[index])
            {
                if (this.FindField(name) is not { } field)
                    throw Find(structure.Placeholders, name) is { } outside ? DocumentTemplateRefusals.PlaceholderOutsideOfRows(outside.Name) : DocumentTemplateRefusals.UnknownPlaceholder(templateName, name, structure);

                var kindOfField = structure.Collections.First(collection => collection.Fields.Contains(field)).Id;
                kind ??= kindOfField;
                if (kind != kindOfField)
                    throw DocumentTemplateRefusals.MixedRow(number, kind, kindOfField);

                if (!filled.Add(field.Name))
                    throw DocumentTemplateRefusals.FilledTwice(field.Name, number);

                values.Add(AnswerOf(field, value, parts));
            }

            if (kind is null || rows[index].All(pair => string.IsNullOrWhiteSpace(pair.Value)))
                throw DocumentTemplateRefusals.EmptyRow(number);

            entries[kind].Add(new FilledEntryAnswer { Values = values });
        }

        return [..entries.Select(pair => new FilledCollectionAnswer { Collection = pair.Key, Entries = pair.Value })];
    }

    /// <summary>
    /// Turns a value into the answer of the AI task: Markdown goes by the IDs of its blocks, anything else as it is.
    /// </summary>
    private static FilledSlotAnswer AnswerOf(DocumentPlaceholder placeholder, string value, MarkdownParts parts) => placeholder.ValueType is DocumentValueType.CONTENT
        ? new() { Slot = placeholder.Name, Blocks = parts.Add(placeholder.Name, value) }
        : new() { Slot = placeholder.Name, Value = value };

    /// <summary>
    /// Finds a placeholder by its name, regardless of letter case, as the template may write it, too.
    /// </summary>
    private static DocumentPlaceholder? Find(IEnumerable<DocumentPlaceholder> placeholders, string name) => placeholders.FirstOrDefault(placeholder => string.Equals(placeholder.Name, name, StringComparison.OrdinalIgnoreCase));

    private DocumentPlaceholder? FindField(string name) => Find(structure.Collections.SelectMany(collection => collection.Fields), name);

    private List<string> IssuesOf(WordFillPlan plan, IReadOnlyList<FilledCollectionAnswer> collections, bool usesToday)
    {
        var issues = new List<string>();
        var unfilled = structure.Placeholders.Where(placeholder => !placeholder.IsGenerated && !placeholder.SlotIds.Any(plan.Slots.ContainsKey)).Select(placeholder => $"'{placeholder.Name}'").ToList();
        if (unfilled.Count > 0)
            issues.Add($"These placeholders of the document template got no value: {string.Join(", ", unfilled)}.");

        if (usesToday)
            issues.Add($"The placeholder '{DATE_NAME}' got the date of today, since the call gave it no value.");

        issues.AddRange(collections.Where(collection => collection.Entries is not { Count: > 0 }).Select(collection => $"The table for '{collection.Collection}' has no row for an entry, since the call passed none."));
        return issues;
    }
}