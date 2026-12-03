using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Tools.TemplatePlaceholders;
using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// Tells what the places of a Word template mean from its placeholders of AI Studio alone, without a model.
/// </summary>
/// <remarks>
/// <para>
/// A template with at least one placeholder AI Studio can fill is prepared: its placeholders take what an export
/// brings, and every other slot stays as the template has it, also a form field. The structure therefore has no
/// regions, and all its slots are fixed text; the AI task which fills the template learns the meaning of each
/// placeholder from the catalog.
/// </para>
/// <para>
/// A placeholder which takes blocks of the content or makes a table of contents stands alone in a paragraph of the
/// body, so that it can become paragraphs, and only once for blocks. The fields of a row which repeats for each entry
/// stand in one row of a table of the body, and a row holds the fields of one collection only. Every placeholder which
/// breaks a rule goes into the issues, so that a check of the template can report it, and stays as it is.
/// </para>
/// </remarks>
public static class PlaceholderStructure
{
    /// <summary>
    /// The kinds of documents, each with the prefixes of placeholders which tell it, the first which fits winning.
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
        var issues = new List<PlaceholderIssue>();
        var placeholders = new List<DocumentPlaceholder>();
        var placeholdersByName = new Dictionary<string, DocumentPlaceholder>(StringComparer.OrdinalIgnoreCase);
        var collections = new List<DocumentCollection>();
        var collectionsById = new Dictionary<string, DocumentCollection>(StringComparer.OrdinalIgnoreCase);
        var blocksInRows = new List<PlacedSlot>();
        foreach (var slot in outline.Slots.Where(slot => slot.Kind is WordSlotKind.PLACEHOLDER))
        {
            var place = PlaceOf(slot);
            var name = slot.Name ?? string.Empty;
            if (slot.Type == WordTemplateOutlineReader.PLACEHOLDER_TYPE_UNSUPPORTED)
            {
                issues.Add(new PlaceholderIssue(PlaceholderIssueKind.NOT_PLAIN_TEXT, name, place, slot.TableRow));
                continue;
            }

            if (!PlaceholderCatalog.TryFind(name, out var placeholder))
            {
                issues.Add(new PlaceholderIssue(PlaceholderIssueKind.UNKNOWN_NAME, name, place, slot.TableRow));
                continue;
            }

            var takesBlocks = placeholder.Kind is TemplatePlaceholderKind.CONTENT or TemplatePlaceholderKind.GENERATED;
            if (takesBlocks && !slot.IsAlone)
            {
                issues.Add(new PlaceholderIssue(PlaceholderIssueKind.NOT_ALONE, placeholder.Name, place, slot.TableRow));
                continue;
            }

            if (PlaceholderCatalog.CollectionOf(placeholder.Name) is { } collectionId)
            {
                if (slot is not { TableRow: { } row, Block: { } block, IsInTextBox: false })
                {
                    issues.Add(new PlaceholderIssue(PlaceholderIssueKind.OUTSIDE_ROW, placeholder.Name, place, slot.TableRow));
                    continue;
                }

                var other = collections.FirstOrDefault(candidate => candidate.Block == block && candidate.Row == row);
                if (other is not null && !other.Id.Equals(collectionId, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new PlaceholderIssue(PlaceholderIssueKind.SEVERAL_COLLECTIONS, placeholder.Name, place, row));
                    continue;
                }

                if (collectionsById.TryGetValue(collectionId, out var collection) && (collection.Block != block || collection.Row != row))
                {
                    issues.Add(new PlaceholderIssue(PlaceholderIssueKind.SEVERAL_ROWS, placeholder.Name, place, row));
                    continue;
                }

                if (collection is null)
                {
                    collection = new DocumentCollection { Id = collectionId, Block = block, Row = row };
                    collectionsById[collectionId] = collection;
                    collections.Add(collection);
                }

                var field = collection.Fields.FirstOrDefault(candidate => candidate.Name == placeholder.Name);
                if (field is null)
                {
                    field = PlaceholderOf(placeholder);
                    collection.Fields.Add(field);
                }
                else if (takesBlocks)
                {
                    issues.Add(new PlaceholderIssue(PlaceholderIssueKind.CONTENT_TWICE, placeholder.Name, place, row));
                    continue;
                }

                field.SlotIds.Add(slot.Id);
                continue;
            }

            if (takesBlocks && (slot.Block is null || slot.IsInTextBox))
            {
                issues.Add(new PlaceholderIssue(PlaceholderIssueKind.OUTSIDE_BODY, placeholder.Name, place, slot.TableRow));
                continue;
            }

            if (!placeholdersByName.TryGetValue(placeholder.Name, out var found))
            {
                found = PlaceholderOf(placeholder);
                placeholdersByName[placeholder.Name] = found;
                placeholders.Add(found);
            }
            else if (placeholder.Kind is TemplatePlaceholderKind.CONTENT)
            {
                issues.Add(new PlaceholderIssue(PlaceholderIssueKind.CONTENT_TWICE, placeholder.Name, place, slot.TableRow));
                continue;
            }

            found.SlotIds.Add(slot.Id);
            if (takesBlocks && slot is { TableRow: { } blockRow, Block: { } tableBlock })
                blocksInRows.Add(new PlacedSlot(slot.Id, found, tableBlock, blockRow));
        }

        // A row which repeats would repeat the blocks or the table of contents of a placeholder of no collection, too:
        foreach (var placed in blocksInRows.Where(placed => collections.Any(collection => collection.Block == placed.Block && collection.Row == placed.Row)))
        {
            placed.Placeholder.SlotIds.Remove(placed.SlotId);
            issues.Add(new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, placed.Placeholder.Name, PlaceholderPlace.TABLE_ROW, placed.Row));
        }

        placeholders.RemoveAll(placeholder => placeholder.SlotIds.Count is 0);
        if (placeholders.Count is 0 && collections.Count is 0)
            return new PlaceholderStructureResult(null, issues);

        var structure = new DocumentStructure
        {
            DocumentKind = DocumentKindOf(placeholders.Select(placeholder => placeholder.Name).Concat(collections.Select(collection => collection.Id))),
            Language = outline.Language,
            Slots = outline.Slots.Select(slot => new DocumentSlotMeaning { Id = slot.Id, Role = DocumentSlotRole.FIXED, ValueType = DocumentValueType.TEXT }).ToList(),
            Placeholders = placeholders,
            Collections = collections,
        };

        return new PlaceholderStructureResult(structure, issues);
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

    private static DocumentPlaceholder PlaceholderOf(TemplatePlaceholder placeholder) => new()
    {
        Name = placeholder.Name,
        Meaning = placeholder.Description,
        ValueType = ValueTypeOf(placeholder.Kind),
        IsGenerated = placeholder.Kind is TemplatePlaceholderKind.GENERATED,
    };

    private static PlaceholderPlace PlaceOf(WordOutlineSlot slot)
    {
        if (slot.TableRow is not null)
            return PlaceholderPlace.TABLE_ROW;

        if (slot.IsInTextBox)
            return PlaceholderPlace.TEXT_BOX;

        return slot.Block is null ? PlaceholderPlace.HEADER_OR_FOOTER : PlaceholderPlace.BODY;
    }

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
    /// A slot of a placeholder which takes blocks, in a row of a table of the body.
    /// </summary>
    private sealed record PlacedSlot(string SlotId, DocumentPlaceholder Placeholder, string Block, int Row);
}