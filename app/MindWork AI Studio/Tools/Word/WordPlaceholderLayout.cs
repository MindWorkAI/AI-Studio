using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tools.Word;

/// <summary>
/// Where the placeholders of AI Studio in a Word template can take what an export brings, and which ones cannot.
/// </summary>
/// <remarks>
/// <para>
/// A placeholder which takes blocks of the content or makes a table of contents stands alone in a paragraph of the
/// body, so that it can become paragraphs, and only once for blocks. One which takes blocks may also stand in a text
/// box of the body, which then holds the content; a table of contents may not. A placeholder which AI Studio makes as
/// a field within a sentence may stand wherever a value may, see WordGeneratedPlaceholders, but neither it nor one
/// which takes blocks in a row which repeats, also not in a table within that row. The fields of a row which repeats
/// for each entry stand in one row of a table of the body, not in a table within it, and a row holds the fields of one
/// collection only. A placeholder in a footnote or an endnote, or
/// in a row within a content control, e.g., one of Word's repeating sections, takes nothing. Every placeholder which
/// breaks a rule goes into the issues, so that a check of the template can report it, and stays as it is.
/// </para>
/// <para>
/// Both the AI task which fills a template and the export without it follow this layout, see PlaceholderStructure and
/// WordPlaceholderFallback.
/// </para>
/// </remarks>
/// <param name="Placeholders">The placeholders outside the rows which repeat, in the order of the template.</param>
/// <param name="Rows">The rows which repeat for each entry.</param>
/// <param name="Issues">The placeholders which AI Studio cannot fill, and why.</param>
/// <param name="SlotsInTextBoxes">The IDs of the slots of placeholders which stand in a text box of the body.</param>
internal sealed record WordPlaceholderLayout(List<WordPlaceholderGroup> Placeholders, List<WordPlaceholderRow> Rows, List<PlaceholderIssue> Issues, HashSet<string> SlotsInTextBoxes)
{
    /// <summary>
    /// Whether the template holds placeholders AI Studio can fill.
    /// </summary>
    public bool HoldsPlaceholders => this.Placeholders.Count > 0 || this.Rows.Count > 0;

    /// <summary>
    /// Whether the placeholders tell where the content goes: a placeholder which takes blocks of the content, or the
    /// fields of a row which repeats, whose entries are the content, e.g., the items of an invoice.
    /// </summary>
    /// <remarks>
    /// Otherwise, the placeholders of a template take only values, e.g., a date or a name, and the rest of the template,
    /// e.g., its sample text, still needs the analysis, see PlaceholderStructure.ForAnalysis.
    /// </remarks>
    public bool PlacesTheContent => this.Rows.Count > 0 || this.HoldsPlaceholderOfTheContent;

    /// <summary>
    /// Whether a placeholder outside the rows which repeat takes blocks of the content, e.g., <c>{{content}}</c>, so that
    /// the content goes there also without the AI task, see WordPlaceholderFallback.PlanOf.
    /// </summary>
    /// <remarks>
    /// Without such a placeholder, the content takes the place of the body when no plan of the AI task fills the
    /// template, also in a template whose rows which repeat tell where the content goes.
    /// </remarks>
    public bool HoldsPlaceholderOfTheContent => this.Placeholders.Any(group => group.Placeholder.Kind is TemplatePlaceholderKind.CONTENT);

    /// <summary>
    /// Reads where the placeholders of a template can take what an export brings.
    /// </summary>
    /// <param name="outline">The outline of the template, see WordTemplateOutlineReader.</param>
    public static WordPlaceholderLayout Of(WordTemplateOutline outline)
    {
        var issues = new List<PlaceholderIssue>();
        var placeholders = new List<WordPlaceholderGroup>();
        var rows = new List<WordPlaceholderRow>();
        var notInRepeatedRows = new List<PlacedSlot>();
        var slotsInTextBoxes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var slot in outline.Slots.Where(slot => slot.Kind is WordSlotKind.PLACEHOLDER))
        {
            var place = PlaceOf(slot);
            var name = slot.Name ?? string.Empty;
            if (slot.IsInNote || slot.IsInRowControl)
            {
                issues.Add(new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, name, place));
                continue;
            }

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

            var isField = WordGeneratedPlaceholders.IsField(placeholder);
            var takesBlocks = placeholder.Kind is TemplatePlaceholderKind.CONTENT || WordGeneratedPlaceholders.TakesParagraphs(placeholder);
            if (takesBlocks && !slot.IsAlone)
            {
                issues.Add(new PlaceholderIssue(PlaceholderIssueKind.NOT_ALONE, placeholder.Name, place, slot.TableRow));
                continue;
            }

            if (PlaceholderCatalog.CollectionOf(placeholder.Name) is { } collection)
            {
                // A field in a table within a row would repeat the whole row around its table, e.g., with a row which
                // names the columns of the inner table:
                if (slot is { IsInInnerTable: true, TableRow: not null })
                {
                    issues.Add(new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, placeholder.Name, place, slot.TableRow));
                    continue;
                }

                if (slot is not { TableRow: { } row, Block: { } block, IsInTextBox: false })
                {
                    issues.Add(new PlaceholderIssue(PlaceholderIssueKind.OUTSIDE_ROW, placeholder.Name, place, slot.TableRow));
                    continue;
                }

                var other = rows.FirstOrDefault(candidate => candidate.Block == block && candidate.Row == row);
                if (other is not null && !other.Collection.Equals(collection, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new PlaceholderIssue(PlaceholderIssueKind.SEVERAL_COLLECTIONS, placeholder.Name, place, row));
                    continue;
                }

                var ofCollection = rows.FirstOrDefault(candidate => candidate.Collection.Equals(collection, StringComparison.OrdinalIgnoreCase));
                if (ofCollection is not null && (ofCollection.Block != block || ofCollection.Row != row))
                {
                    issues.Add(new PlaceholderIssue(PlaceholderIssueKind.SEVERAL_ROWS, placeholder.Name, place, row));
                    continue;
                }

                if (ofCollection is null)
                {
                    ofCollection = new WordPlaceholderRow(collection, block, row, []);
                    rows.Add(ofCollection);
                }

                var field = ofCollection.Fields.FirstOrDefault(candidate => candidate.Placeholder == placeholder);
                if (field is null)
                {
                    field = new WordPlaceholderGroup(placeholder, []);
                    ofCollection.Fields.Add(field);
                }
                else if (takesBlocks)
                {
                    issues.Add(new PlaceholderIssue(PlaceholderIssueKind.CONTENT_TWICE, placeholder.Name, place, row));
                    continue;
                }

                field.SlotIds.Add(slot.Id);
                continue;
            }

            // A header or a footer takes no blocks. A text box of the body takes the content, but no table of contents:
            if (takesBlocks && slot.Block is null)
            {
                issues.Add(new PlaceholderIssue(PlaceholderIssueKind.OUTSIDE_BODY, placeholder.Name, place, slot.TableRow));
                continue;
            }

            if (WordGeneratedPlaceholders.TakesParagraphs(placeholder) && slot.IsInTextBox)
            {
                issues.Add(new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, placeholder.Name, place, slot.TableRow));
                continue;
            }

            var found = placeholders.FirstOrDefault(candidate => candidate.Placeholder == placeholder);
            if (found is null)
            {
                found = new WordPlaceholderGroup(placeholder, []);
                placeholders.Add(found);
            }
            else if (placeholder.Kind is TemplatePlaceholderKind.CONTENT)
            {
                issues.Add(new PlaceholderIssue(PlaceholderIssueKind.CONTENT_TWICE, placeholder.Name, place, slot.TableRow));
                continue;
            }

            found.SlotIds.Add(slot.Id);
            if (slot.IsInTextBox)
                slotsInTextBoxes.Add(slot.Id);

            if ((takesBlocks || isField) && slot is { TableRow: { } blockRow, Block: { } tableBlock })
                notInRepeatedRows.Add(new PlacedSlot(slot.Id, found, tableBlock, blockRow));
        }

        // A row which repeats would repeat the blocks, the table of contents, or the field of a placeholder of no collection, too:
        foreach (var placed in notInRepeatedRows.Where(placed => rows.Any(row => row.Block == placed.Block && row.Row == placed.Row)))
        {
            placed.Group.SlotIds.Remove(placed.SlotId);
            issues.Add(new PlaceholderIssue(PlaceholderIssueKind.NOT_SUPPORTED, placed.Group.Placeholder.Name, PlaceholderPlace.TABLE_ROW, placed.Row));
        }

        // Texts which only look like placeholders take nothing either, and the check reports them after the placeholders:
        issues.AddRange(outline.PlaceholderLookalikes);
        placeholders.RemoveAll(group => group.SlotIds.Count is 0);
        return new WordPlaceholderLayout(placeholders, rows, issues, slotsInTextBoxes);
    }

    private static PlaceholderPlace PlaceOf(WordOutlineSlot slot)
    {
        if (slot.IsInNote)
            return PlaceholderPlace.NOTE;

        if (slot.IsInRowControl)
            return PlaceholderPlace.CONTENT_CONTROL_ROW;

        if (slot.TableRow is not null)
            return PlaceholderPlace.TABLE_ROW;

        if (slot.IsInTextBox)
            return PlaceholderPlace.TEXT_BOX;

        return slot.Block is null ? PlaceholderPlace.HEADER_OR_FOOTER : PlaceholderPlace.BODY;
    }

    /// <summary>
    /// A slot of a placeholder which a row which repeats must not hold, in a row of a table of the body.
    /// </summary>
    private sealed record PlacedSlot(string SlotId, WordPlaceholderGroup Group, string Block, int Row);
}