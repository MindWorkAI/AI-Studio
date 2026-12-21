using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Tools.TemplatePlaceholders;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// Tells what the places of a Word template mean from its placeholders of AI Studio alone, without a model.
/// </summary>
/// <remarks>
/// <para>
/// The placeholders of a template take what an export brings, and the AI task which fills the template learns the
/// meaning of each one from the catalog. Where a placeholder can stand, WordPlaceholderLayout tells. A template whose
/// placeholders tell where the content goes, through a placeholder of the content or the rows of a collection, is
/// prepared: every other slot stays as the template has it, also a form field, so its structure has no regions, all
/// its slots are fixed text, and no model analyzes it.
/// </para>
/// <para>
/// A template whose placeholders take only values, e.g., a date and a name, is partly prepared: the analysis still
/// finds out what the rest means, e.g., which sample text the content replaces, from an outline without the slots of
/// the placeholders (ForAnalysis). Its placeholders stay fixed parts which AI Studio fills by their names, and Merge
/// adds them to what the analysis found.
/// </para>
/// </remarks>
public static class PlaceholderStructure
{
    /// <summary>
    /// The kinds of documents, each with the prefixes of placeholders which tell it, the first which fits winning.
    /// Placeholders which AI Studio makes itself tell no kind, e.g., the heading of the current section.
    /// </summary>
    /// <remarks>
    /// Invoices, quotes, and orders all list items with totals, so those tell an invoice only when no placeholder of
    /// a quote or an order does. An invoice often names the order and its delivery, so its own placeholders win.
    /// </remarks>
    private static readonly DocumentKindRule[] DOCUMENT_KINDS =
    [
        new("minutes", ["minutes", "meeting", "agendaItem", "actionItem", "participant"]),
        new("invoice", ["invoice"]),
        new("quote", ["quote"]),
        new("order", ["order", "delivery"]),
        new("invoice", ["lineItem", "total"]),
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
    /// <returns>The structure of the placeholders, whether they tell where the content goes, and the placeholders AI Studio cannot fill.</returns>
    public static PlaceholderStructureResult Of(WordTemplateOutline outline)
    {
        var layout = WordPlaceholderLayout.Of(outline);
        if (!layout.HoldsPlaceholders)
            return new PlaceholderStructureResult(null, layout.Issues, false, false);

        var placeholders = layout.Placeholders.Select(PlaceholderOf).ToList();
        var collections = layout.Rows.Select(row => new DocumentCollection { Id = row.Collection, Block = row.Block, Row = row.Row, Fields = row.Fields.Select(PlaceholderOf).ToList() }).ToList();
        var structure = new DocumentStructure
        {
            DocumentKind = DocumentKindOf(placeholders.Where(placeholder => !placeholder.IsGenerated).Select(placeholder => placeholder.Name).Concat(collections.Select(collection => collection.Id))),
            Language = outline.Language,
            Slots = outline.Slots.Select(FixedSlotOf).ToList(),
            Placeholders = placeholders,
            Collections = collections,
        };

        return new PlaceholderStructureResult(structure, layout.Issues, layout.PlacesTheContent, layout.HoldsPlaceholderOfTheContent);
    }

    /// <summary>
    /// Returns the outline of a partly prepared template which the analysis reads: without the slots of placeholders,
    /// and with the names of the placeholders which each block holds.
    /// </summary>
    /// <remarks>
    /// AI Studio fills the valid placeholders by their names, and the others stay as text, which the check of the
    /// template reports, so no slot of a placeholder is left for the analysis. A block with a valid placeholder, also
    /// in one of its cells, is a fixed part of the template, which no region may take. The outline itself stays as it
    /// is, since the AI task which fills the template needs its slots.
    /// </remarks>
    /// <param name="outline">The outline of the template, see WordTemplateOutlineReader.</param>
    /// <param name="placeholders">The structure of its placeholders, see Of.</param>
    /// <returns>The outline for the analysis.</returns>
    public static WordTemplateOutline ForAnalysis(WordTemplateOutline outline, DocumentStructure placeholders)
    {
        var namesOfSlots = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var placeholder in placeholders.Placeholders.Concat(placeholders.Collections.SelectMany(collection => collection.Fields)))
            foreach (var slotId in placeholder.SlotIds)
                namesOfSlots[slotId] = placeholder.Name;

        var namesOfBlocks = outline.Slots
            .Where(slot => slot.Block is not null && namesOfSlots.ContainsKey(slot.Id))
            .GroupBy(slot => slot.Block!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(slot => namesOfSlots[slot.Id]).Distinct(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);

        return outline with
        {
            Slots = outline.Slots.Where(slot => slot.Kind is not WordSlotKind.PLACEHOLDER).ToList(),
            Blocks = outline.Blocks.Select(block => namesOfBlocks.TryGetValue(block.Id, out var names) ? block with { Placeholders = names } : block).ToList(),
        };
    }

    /// <summary>
    /// Adds the placeholders of a partly prepared template to what the analysis found out about the rest of it.
    /// </summary>
    /// <remarks>
    /// The slots, regions, kind, and language come from the analysis; the slots of the placeholders are fixed text,
    /// whose placeholders take their values by their names.
    /// </remarks>
    /// <param name="analysis">What the analysis found out, see ForAnalysis.</param>
    /// <param name="placeholders">The structure of the placeholders, see Of.</param>
    /// <param name="outline">The whole outline of the template.</param>
    /// <returns>The structure of the template.</returns>
    public static DocumentStructure Merge(DocumentStructure analysis, DocumentStructure placeholders, WordTemplateOutline outline)
    {
        var meanings = analysis.Slots.ToDictionary(meaning => meaning.Id, StringComparer.Ordinal);
        return new DocumentStructure
        {
            DocumentKind = analysis.DocumentKind,
            Language = analysis.Language,
            Slots = outline.Slots.Select(slot => slot.Kind is not WordSlotKind.PLACEHOLDER && meanings.TryGetValue(slot.Id, out var meaning) ? meaning : FixedSlotOf(slot)).ToList(),
            Regions = analysis.Regions,
            Placeholders = placeholders.Placeholders,
            Collections = placeholders.Collections,
        };
    }

    /// <summary>
    /// Whether a stored analysis of a partly prepared template still fits its placeholders.
    /// </summary>
    /// <remarks>
    /// A name which a newer version of AI Studio added to the catalog turns text of the template into a placeholder,
    /// e.g., within sample text which the content replaces, or within a value which the analysis found. The file
    /// stays the same, so its stored analysis would still count.
    /// </remarks>
    /// <param name="analysis">The stored analysis.</param>
    /// <param name="forAnalysis">The outline for the analysis, see ForAnalysis.</param>
    /// <returns>Whether no region holds a block with a placeholder and no slot which the analysis fills is one.</returns>
    public static bool Fits(DocumentStructure analysis, WordTemplateOutline forAnalysis)
    {
        var slotIds = forAnalysis.Slots.Select(slot => slot.Id).ToHashSet(StringComparer.Ordinal);
        if (analysis.Slots.Any(meaning => meaning.Role is not DocumentSlotRole.FIXED && !slotIds.Contains(meaning.Id)))
            return false;

        var indexes = forAnalysis.Blocks.Select((block, index) => new BlockIndex(block.Id, index)).ToDictionary(entry => entry.Id, entry => entry.Index, StringComparer.Ordinal);
        foreach (var region in analysis.Regions)
        {
            if (!indexes.TryGetValue(region.FirstBlock, out var first) || !indexes.TryGetValue(region.LastBlock, out var last))
                return false;

            if (forAnalysis.Blocks.Skip(first).Take(last - first + 1).Any(block => block.Placeholders is { Count: > 0 }))
                return false;
        }

        return true;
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

    private static DocumentSlotMeaning FixedSlotOf(WordOutlineSlot slot) => new() { Id = slot.Id, Role = DocumentSlotRole.FIXED, ValueType = DocumentValueType.TEXT };

    private static string DocumentKindOf(IEnumerable<string> names)
    {
        var prefixes = names.Select(name => name.Split('.')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return DOCUMENT_KINDS.FirstOrDefault(rule => rule.Prefixes.Any(prefixes.Contains))?.Kind ?? DEFAULT_DOCUMENT_KIND;
    }

    /// <summary>
    /// A kind of document and the prefixes of placeholders which tell it.
    /// </summary>
    private sealed record DocumentKindRule(string Kind, string[] Prefixes);

    /// <summary>
    /// A block of the outline, by its ID and its index.
    /// </summary>
    private readonly record struct BlockIndex(string Id, int Index);
}