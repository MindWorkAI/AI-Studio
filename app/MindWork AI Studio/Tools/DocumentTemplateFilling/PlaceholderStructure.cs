using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Tools.TemplatePlaceholders;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// Tells what the places of a Word template mean from its placeholders of AI Studio alone, without a model.
/// </summary>
/// <remarks>
/// A template with at least one placeholder AI Studio can fill is prepared: its placeholders take what an export
/// brings, and every other slot stays as the template has it, also a form field. The structure therefore has no
/// regions, and all its slots are fixed text; the AI task which fills the template learns the meaning of each
/// placeholder from the catalog. Where a placeholder can stand, WordPlaceholderLayout tells.
/// </remarks>
public static class PlaceholderStructure
{
    /// <summary>
    /// The kinds of documents, each with the prefixes of placeholders which tell it, the first which fits winning.
    /// Placeholders which AI Studio makes itself tell no kind, e.g., the heading of the current section.
    /// </summary>
    private static readonly DocumentKindRule[] DOCUMENT_KINDS =
    [
        new("minutes", ["minutes", "meeting", "agendaItem", "actionItem", "participant"]),
        new("invoice", ["invoice", "lineItem", "total"]),
        new("quote", ["quote"]),
        new("order", ["order", "delivery"]),
        new("letter", ["letter", "recipient"]),
        new("report", ["report", "project", "section", "milestone", "risk", "revision"]),
        new("review", ["review"]),
        new("laboratory notebook", ["experiment", "labNotebook"]),
        new("legal document", ["court", "case", "client", "attorney"]),
        new("contract", ["contract"]),
        new("medical document", ["patient", "medical"]),
        new("administrative document", ["authority", "application", "applicant", "notice"]),
        new("academic document", ["thesis", "student", "course", "exam", "university"]),
        new("travel report", ["trip"]),
    ];

    private const string DEFAULT_DOCUMENT_KIND = "document";

    /// <summary>
    /// Reads the placeholders of a Word template.
    /// </summary>
    /// <param name="outline">The outline of the template, see WordTemplateOutlineReader.</param>
    /// <returns>The structure of a prepared template, and the placeholders AI Studio cannot fill.</returns>
    public static PlaceholderStructureResult Of(WordTemplateOutline outline)
    {
        var layout = WordPlaceholderLayout.Of(outline);
        if (!layout.IsPrepared)
            return new PlaceholderStructureResult(null, layout.Issues);

        var placeholders = layout.Placeholders.Select(PlaceholderOf).ToList();
        var collections = layout.Rows.Select(row => new DocumentCollection { Id = row.Collection, Block = row.Block, Row = row.Row, Fields = row.Fields.Select(PlaceholderOf).ToList() }).ToList();
        var structure = new DocumentStructure
        {
            DocumentKind = DocumentKindOf(placeholders.Where(placeholder => !placeholder.IsGenerated).Select(placeholder => placeholder.Name).Concat(collections.Select(collection => collection.Id))),
            Language = outline.Language,
            Slots = outline.Slots.Select(slot => new DocumentSlotMeaning { Id = slot.Id, Role = DocumentSlotRole.FIXED, ValueType = DocumentValueType.TEXT }).ToList(),
            Placeholders = placeholders,
            Collections = collections,
        };

        return new PlaceholderStructureResult(structure, layout.Issues);
    }

    /// <summary>
    /// Returns the kind of value which a placeholder of a kind takes.
    /// </summary>
    public static DocumentValueType ValueTypeOf(TemplatePlaceholderKind kind) => kind switch
    {
        TemplatePlaceholderKind.LINES => DocumentValueType.MULTILINE_TEXT,
        TemplatePlaceholderKind.LIST => DocumentValueType.LIST,
        TemplatePlaceholderKind.DATE => DocumentValueType.DATE,
        TemplatePlaceholderKind.TIME => DocumentValueType.TIME,
        TemplatePlaceholderKind.NUMBER => DocumentValueType.NUMBER,
        TemplatePlaceholderKind.CONTENT => DocumentValueType.CONTENT,

        _ => DocumentValueType.TEXT,
    };

    private static DocumentPlaceholder PlaceholderOf(WordPlaceholderGroup group) => new()
    {
        Name = group.Placeholder.Name,
        Meaning = group.Placeholder.Description,
        ValueType = ValueTypeOf(group.Placeholder.Kind),
        IsGenerated = group.Placeholder.Kind is TemplatePlaceholderKind.GENERATED,
        SlotIds = [..group.SlotIds],
    };

    private static string DocumentKindOf(IEnumerable<string> names)
    {
        var prefixes = names.Select(name => name.Split('.')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return DOCUMENT_KINDS.FirstOrDefault(rule => rule.Prefixes.Any(prefixes.Contains))?.Kind ?? DEFAULT_DOCUMENT_KIND;
    }

    /// <summary>
    /// A kind of document and the prefixes of placeholders which tell it.
    /// </summary>
    private sealed record DocumentKindRule(string Kind, string[] Prefixes);
}