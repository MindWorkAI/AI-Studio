using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.Tools.Word;

namespace AIStudio.AIOperations.DocumentTemplateFilling;

/// <summary>
/// Checks what a model answered about filling a Word template, and turns it into the plan which the writer follows.
/// </summary>
/// <remarks>
/// This is the only way from the answer of a model to the writer. An answer counts only when it fits the template
/// and the content exactly: every slot and region it names is one to fill, every value fits its slot, and every
/// block of the content goes to exactly one place, is replaced by blocks the model wrote anew, or is left out for a
/// reason. A reason has to fit the answer: a block which a slot holds needs a value other than a check box, and one
/// which the text of a cell holds needs the permission to write blocks anew. A template with a place for blocks gets
/// some of the content there, and the plan keeps what the model left out, so that the export can tell the user. Each
/// block written anew goes to exactly one place. The cells of aligned columns take blocks as well, which
/// follow the order of the content row by row, besides the Markdown the model writes for them, e.g., a note beside an
/// entry; a row with nothing in it goes. Anything else is no usable answer, rather than a plan
/// which would let an export lose content or overwrite the wrong part of a template. The writer then trusts the plan
/// and checks only what the opened document itself tells, before its first change.
/// </remarks>
internal static class DocumentTemplateFillingChecker
{
    /// <summary>
    /// The form of a date in an answer.
    /// </summary>
    internal const string ISO_DATE = "yyyy-MM-dd";

    /// <summary>
    /// The type of a list in the outline which takes only one of its entries, unlike a combo box.
    /// </summary>
    private const string DROPDOWN = "dropdown";

    private const string PLACE_OF_OMITTED_BLOCKS = "the list of blocks left out";

    private static readonly string[] CHECKED = ["true", "checked", "yes"];

    private static readonly string[] UNCHECKED = ["false", "unchecked", "no"];

    /// <summary>
    /// The forms of a time of day in an answer.
    /// </summary>
    private static readonly string[] TIME_FORMATS = ["HH:mm", "H:mm"];

    /// <summary>
    /// Returns the ID of a block of the content, e.g., "C1" for the first one.
    /// </summary>
    /// <param name="index">The index of the block, starting with 0.</param>
    public static string ContentBlockIdOf(int index) => $"C{WordNumbers.Write(index + 1)}";

    /// <summary>
    /// The letter which starts the ID of a block which the model writes anew, e.g., "N1".
    /// </summary>
    internal const char REWRITTEN_BLOCK_PREFIX = 'N';

    /// <summary>
    /// Returns the slots a model may fill: those which hold a value that differs from document to document.
    /// </summary>
    /// <param name="structure">What the places of the template mean.</param>
    public static List<DocumentSlotMeaning> FillableSlotsOf(DocumentStructure structure) => structure.Slots.Where(slot => slot.Role is DocumentSlotRole.VALUE).ToList();

    /// <summary>
    /// Returns the regions a model may fill: every region in which the content runs as it comes, aligned columns
    /// which make up their section as a whole, and tables which take the content row by row.
    /// </summary>
    /// <remarks>
    /// AI Studio writes aligned columns as a table over the whole width of the text, in place of the columns of
    /// their section. Columns which share their section with other text stay as they are. A table takes the rows
    /// itself, one copy of its pattern row for each, see WordTableRows.
    /// </remarks>
    /// <param name="outline">The outline of the template.</param>
    /// <param name="structure">What the parts of the template mean.</param>
    public static List<DocumentRegion> FillableRegionsOf(WordTemplateOutline outline, DocumentStructure structure) => structure.Regions.Where(region => region.Kind is DocumentRegionKind.FLOW || IsTable(outline, region) || MakesUpItsSection(outline, region)).ToList();

    /// <summary>
    /// Checks an answer against the template and the content, and turns it into a plan.
    /// </summary>
    /// <param name="reply">The answer of the model.</param>
    /// <param name="request">The request the model answered.</param>
    /// <returns>The result, with IsAnswered being false when the answer is not usable.</returns>
    public static DocumentTemplateFillingResult Check(DocumentTemplateFillingAnswer reply, DocumentTemplateFillingRequest request)
    {
        var outlineSlots = request.Outline.Slots.ToDictionary(slot => slot.Id, StringComparer.Ordinal);
        var targets = SlotTargetsOf(request.Structure, outlineSlots);
        var placements = new ContentPlacements(request.ContentBlocks.Count);
        var culture = CultureOf(request);
        if (ListWithNullOf(reply) is { } listWithNull)
            return DocumentTemplateFillingResult.NotAnswered($"The AI wrote null among the {listWithNull}.");

        //
        // The blocks written anew, which the slots and regions name like those of the content:
        //
        if (reply.Rewritten is { Count: > 0 } && !request.MayRewrite)
            return DocumentTemplateFillingResult.NotAnswered("The AI wrote blocks anew, although it was to take every block of the content over as it is.");

        var rewritten = new List<string>();
        foreach (var block in reply.Rewritten ?? [])
        {
            var markdown = (block.Markdown ?? string.Empty).ReplaceLineEndings("\n").Trim();
            if (!placements.TryAddRewritten(block.Id?.Trim() ?? string.Empty, block.Replaces ?? [], markdown, out var issue))
                return DocumentTemplateFillingResult.NotAnswered(issue);

            rewritten.Add(markdown);
        }

        //
        // The slots:
        //
        var slots = new Dictionary<string, WordSlotFill>(StringComparer.Ordinal);
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in reply.Values ?? [])
        {
            var id = value.Slot?.Trim() ?? string.Empty;
            if (!targets.TryGetValue(id, out var target))
                return DocumentTemplateFillingResult.NotAnswered($"The AI filled \"{Quote(id)}\", which is no slot of the template to fill.");

            if (!named.Add(target.Meaning.Id))
                return DocumentTemplateFillingResult.NotAnswered($"The AI filled the slot {target.Meaning.Id} twice.");

            var fill = FillOf(value, target.Meaning, target.Slot, culture, placements, out var issue, out var valueIssue);
            if (issue is not null)
                return DocumentTemplateFillingResult.NotAnswered(issue, valueIssue);

            // A placeholder may stand at several places, e.g., the date of a meeting in the text and in a header:
            if (fill is not null)
                foreach (var slotId in target.SlotIds)
                    slots[slotId] = fill;
        }

        //
        // The rows of a prepared template which repeat for each entry:
        //
        var collectionsById = request.Structure.Collections.ToDictionary(collection => collection.Id, StringComparer.OrdinalIgnoreCase);
        var collections = new Dictionary<string, WordCollectionFill>(StringComparer.OrdinalIgnoreCase);
        foreach (var answer in reply.Collections ?? [])
        {
            var id = answer?.Collection?.Trim() ?? string.Empty;
            if (answer is null || !collectionsById.TryGetValue(id, out var collection))
                return DocumentTemplateFillingResult.NotAnswered($"The AI filled \"{Quote(id)}\", which is no collection of the template.");

            if (collections.ContainsKey(collection.Id))
                return DocumentTemplateFillingResult.NotAnswered($"The AI filled the collection {collection.Id} twice.");

            var fill = CollectionFillOf(answer, collection, request.Outline, outlineSlots, culture, placements, out var issue, out var valueIssue);
            if (fill is null)
                return DocumentTemplateFillingResult.NotAnswered(issue ?? $"The AI filled the collection {collection.Id} in a way which does not fit it.", valueIssue);

            collections[collection.Id] = fill;
        }

        if (request.Structure.Collections.FirstOrDefault(collection => !collections.ContainsKey(collection.Id)) is { } missingCollection)
            return DocumentTemplateFillingResult.NotAnswered($"The AI said nothing about the collection {missingCollection.Id}.");

        //
        // The regions:
        //
        var fillableRegions = FillableRegionsOf(request.Outline, request.Structure);
        var regionsById = fillableRegions.ToDictionary(region => region.Id, StringComparer.Ordinal);
        var regions = new Dictionary<string, WordRegionFill>(StringComparer.Ordinal);
        foreach (var answer in reply.Regions ?? [])
        {
            var id = answer.Region?.Trim() ?? string.Empty;
            if (!regionsById.TryGetValue(id, out var region))
                return DocumentTemplateFillingResult.NotAnswered($"The AI filled \"{Quote(id)}\", which is no region of the template to fill.");

            if (regions.ContainsKey(id))
                return DocumentTemplateFillingResult.NotAnswered($"The AI filled the region {id} twice.");

            var fill = RegionFillOf(answer, region, request.Outline, placements, out var issue);
            if (fill is null)
                return DocumentTemplateFillingResult.NotAnswered(issue ?? $"The AI filled the region {id} in a way which does not fit it.");

            regions[id] = fill;
        }

        if (fillableRegions.FirstOrDefault(region => !regions.ContainsKey(region.Id)) is { } missingRegion)
            return DocumentTemplateFillingResult.NotAnswered($"The AI said nothing about the region {missingRegion.Id}.");

        //
        // The blocks left out. A check box says nothing which a block could say, and the text of a cell may take the
        // place of blocks only where the model may write blocks anew; without that, a cell takes them by their IDs:
        //
        var hasValues = slots.Values.Concat(collections.Values.SelectMany(collection => collection.Entries.SelectMany(entry => entry.Values))).Any(fill => fill.Blocks.Count is 0 && fill.IsChecked is null);
        var hasWrittenCells = regions.Values.Any(fill => fill.Rows?.Any(row => row.Any(cell => cell.Markdown.Length > 0)) is true);
        var omittedBlocks = new List<int>();
        foreach (var omitted in reply.Omitted ?? [])
        {
            var id = omitted.Block?.Trim() ?? string.Empty;
            if (!ModelAnswerNames.TryRead<ContentOmission>(omitted.Reason, out var reason))
                return DocumentTemplateFillingResult.NotAnswered($"The AI left out \"{Quote(id)}\" for the unknown reason \"{Quote(omitted.Reason)}\".");

            if (reason is ContentOmission.IN_SLOT && !hasValues)
                return DocumentTemplateFillingResult.NotAnswered($"The AI left out {Quote(id)} because a slot holds it, but filled no slot with a value other than a check box.");

            if (reason is ContentOmission.IN_COLUMNS && !request.MayRewrite)
                return DocumentTemplateFillingResult.NotAnswered($"The AI left out {Quote(id)} because aligned columns hold it, although it was to take every block of the content over as it is.");

            if (reason is ContentOmission.IN_COLUMNS && !hasWrittenCells)
                return DocumentTemplateFillingResult.NotAnswered($"The AI left out {Quote(id)} because aligned columns hold it, but wrote no text into a cell.");

            if (placements.TryPlace([id], PLACE_OF_OMITTED_BLOCKS, false, out var issue) is not [var block])
                return DocumentTemplateFillingResult.NotAnswered(issue ?? $"The AI left out \"{Quote(id)}\", which is no block of the content.");

            omittedBlocks.Add(block.Index);
        }

        if (placements.FirstUnplaced is { } unplaced)
            return DocumentTemplateFillingResult.NotAnswered($"The AI neither placed nor left out the block {ContentBlockIdOf(unplaced)}.");

        if (placements.FirstUnplacedRewritten is { } unplacedRewritten)
            return DocumentTemplateFillingResult.NotAnswered($"The AI wrote the block {unplacedRewritten} anew but placed it nowhere.");

        if (request.ContentBlocks.Count > 0 && slots.Count is 0 && regions.Values.All(fill => fill.Blocks.Count is 0 && fill.Rows is not { Count: > 0 }) && collections.Values.All(fill => fill.Entries.Count is 0))
            return DocumentTemplateFillingResult.NotAnswered("The AI put nothing of the content into the template.");

        //
        // A template with a place for blocks gets some of the content there. Otherwise, a plan could leave out the whole
        // content, e.g., as remarks to the user beside a single value. A form of values alone may hold all of it in them:
        //
        if (request.ContentBlocks.Count > 0 && TakesBlocks(request.Structure, fillableRegions) && !HoldsBlocks(slots, regions, collections, request.MayRewrite))
            return DocumentTemplateFillingResult.NotAnswered("The AI put no block of the content where the template takes blocks.");

        var unfilled = request.Structure.Slots
            .Where(meaning => meaning.Role is DocumentSlotRole.SAMPLE || (meaning.Role is DocumentSlotRole.VALUE && !slots.ContainsKey(meaning.Id)))
            .Select(meaning => meaning.Id)
            .Concat(request.Structure.Placeholders.Where(placeholder => !placeholder.IsGenerated && !placeholder.SlotIds.Any(slots.ContainsKey)).SelectMany(placeholder => placeholder.SlotIds))
            .ToList();

        var generated = request.Structure.Placeholders.Where(placeholder => placeholder.IsGenerated).SelectMany(placeholder => placeholder.SlotIds).ToList();
        omittedBlocks.Sort();
        return new(true, string.Empty, new WordFillPlan(slots, regions, unfilled, rewritten) { Generated = generated, Collections = collections.Values.ToList(), Omitted = omittedBlocks });
    }

    /// <summary>
    /// Whether a template has a place which takes blocks of the content: a region, a slot, or a field of an entry.
    /// </summary>
    private static bool TakesBlocks(DocumentStructure structure, IReadOnlyList<DocumentRegion> fillableRegions)
    {
        return fillableRegions.Count > 0
               || FillableSlotsOf(structure).Any(meaning => meaning.ValueType is DocumentValueType.CONTENT)
               || structure.Placeholders.Any(placeholder => !placeholder.IsGenerated && placeholder.ValueType is DocumentValueType.CONTENT)
               || structure.Collections.Any(collection => collection.Fields.Any(field => field.ValueType is DocumentValueType.CONTENT));
    }

    /// <summary>
    /// Names the list of an answer which holds null, e.g., in place of a value which the model skipped: JSON allows
    /// that, whatever the types of the answer say.
    /// </summary>
    /// <returns>The name of the list; null when none holds null.</returns>
    private static string? ListWithNullOf(DocumentTemplateFillingAnswer reply)
    {
        if (HoldsNull(reply.Values))
            return "values";

        if (HoldsNull(reply.Regions))
            return "regions";

        if (HoldsNull(reply.Omitted))
            return "blocks left out";

        return HoldsNull(reply.Rewritten) ? "blocks written anew" : null;
    }

    private static bool HoldsNull(IEnumerable<object?>? list) => list?.Contains(null) is true;

    /// <summary>
    /// Whether a plan puts content where a template takes blocks: a block of the content or one written anew, or, when
    /// the model may write blocks anew, the text of a cell of aligned columns, which may then take the place of blocks.
    /// </summary>
    private static bool HoldsBlocks(Dictionary<string, WordSlotFill> slots, Dictionary<string, WordRegionFill> regions, Dictionary<string, WordCollectionFill> collections, bool mayRewrite)
    {
        return slots.Values.Any(fill => fill.Blocks.Count > 0)
               || regions.Values.Any(fill => fill.Blocks.Count > 0 || fill.Rows?.Any(row => row.Any(cell => cell.Blocks.Count > 0 || (mayRewrite && cell.Markdown.Length > 0))) is true)
               || collections.Values.Any(collection => collection.Entries.Any(entry => entry.Values.Any(fill => fill.Blocks.Count > 0)));
    }

    /// <summary>
    /// Checks what the model put into the entries of a row which repeats.
    /// </summary>
    /// <remarks>
    /// Each value fits its field as a value fits its slot. The blocks of all entries follow the order of the content,
    /// entry by entry, as in any other place. An entry without anything in it goes, and a field which an entry leaves
    /// out stays empty in its copy of the row, e.g., the tasks of an agenda item which has none.
    /// </remarks>
    /// <returns>The entries; null when they do not fit, which the issue tells.</returns>
    private static WordCollectionFill? CollectionFillOf(FilledCollectionAnswer answer, DocumentCollection collection, WordTemplateOutline outline, IReadOnlyDictionary<string, WordOutlineSlot> outlineSlots, CultureInfo culture, ContentPlacements placements, out string? issue, out SlotValueIssue? valueIssue)
    {
        issue = null;
        valueIssue = null;
        // The row may lie behind the blocks which the outline lists:
        if (WordOutlineBlock.IndexOfId(collection.Block) is not { } block || block >= outline.Blocks.Count + (outline.OmittedBlocks ?? 0) || collection.Fields.Any(field => field.SlotIds.Count is 0 || !outlineSlots.ContainsKey(field.SlotIds[0])))
        {
            issue = $"The collection {collection.Id} names places which the template does not have.";
            return null;
        }

        var fields = collection.Fields.ToDictionary(field => field.Name, StringComparer.OrdinalIgnoreCase);
        var entries = new List<Dictionary<string, WordSlotFill>>();
        var blockIds = new List<string>();
        var blocksOfFields = new List<EntryBlocks>();
        foreach (var entryAnswer in answer.Entries ?? [])
        {
            var entry = new Dictionary<string, WordSlotFill>(StringComparer.OrdinalIgnoreCase);
            var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var value in entryAnswer?.Values ?? [])
            {
                var name = value?.Slot?.Trim() ?? string.Empty;
                if (value is null || !fields.TryGetValue(name, out var field))
                {
                    issue = $"The AI filled \"{Quote(name)}\" in an entry of the collection {collection.Id}, which is no field of it.";
                    return null;
                }

                if (!named.Add(field.Name))
                {
                    issue = $"The AI filled the field {field.Name} twice in one entry.";
                    return null;
                }

                if (field.ValueType is DocumentValueType.CONTENT)
                {
                    if (!string.IsNullOrWhiteSpace(value.Value))
                    {
                        issue = $"The AI wrote a text into the field {field.Name}, which takes blocks of the content instead.";
                        return null;
                    }

                    if (value.Blocks is { Count: > 0 } ids)
                    {
                        blocksOfFields.Add(new EntryBlocks(entries.Count, field.Name, ids.Count));
                        blockIds.AddRange(ids);
                    }

                    continue;
                }

                var meaning = new DocumentSlotMeaning { Id = field.Name, Role = DocumentSlotRole.VALUE, Meaning = field.Meaning, ValueType = field.ValueType };
                var fill = FillOf(value, meaning, outlineSlots[field.SlotIds[0]], culture, placements, out issue, out valueIssue);
                if (issue is not null)
                    return null;

                if (fill is not null)
                    entry[field.Name] = fill;
            }

            entries.Add(entry);
        }

        var placed = placements.TryPlace(blockIds, $"the collection {collection.Id}", true, out issue);
        if (placed is null)
            return null;

        var next = 0;
        foreach (var blocks in blocksOfFields)
        {
            entries[blocks.Entry][blocks.Field] = new WordSlotFill(string.Empty, null, null, placed.GetRange(next, blocks.Count));
            next += blocks.Count;
        }

        return new WordCollectionFill(block, collection.Row, collection.Fields.SelectMany(field => field.SlotIds).ToList(), entries.Where(entry => entry.Count > 0).ToList());
    }

    /// <summary>
    /// Returns the slots a model may fill, by the ID under which the prompt names them.
    /// </summary>
    /// <remarks>
    /// A slot which the analysis found goes by its ID, e.g., "S3", exactly as the prompt names it. A placeholder of AI
    /// Studio goes by its name, e.g., "meeting.date", regardless of letter case, as the template may write it, and a
    /// value goes into every slot of the placeholder. A template whose placeholders take only values has both.
    /// </remarks>
    private static SlotTargets SlotTargetsOf(DocumentStructure structure, IReadOnlyDictionary<string, WordOutlineSlot> outlineSlots)
    {
        var byId = FillableSlotsOf(structure)
            .Where(meaning => outlineSlots.ContainsKey(meaning.Id))
            .ToDictionary(meaning => meaning.Id, meaning => new SlotTarget(meaning, outlineSlots[meaning.Id], [meaning.Id]), StringComparer.Ordinal);

        var byName = structure.Placeholders
            .Where(placeholder => !placeholder.IsGenerated && placeholder.SlotIds.Count > 0 && outlineSlots.ContainsKey(placeholder.SlotIds[0]))
            .ToDictionary(
                placeholder => placeholder.Name,
                placeholder => new SlotTarget(new DocumentSlotMeaning { Id = placeholder.Name, Role = DocumentSlotRole.VALUE, Meaning = placeholder.Meaning, ValueType = placeholder.ValueType }, outlineSlots[placeholder.SlotIds[0]], placeholder.SlotIds),
                StringComparer.OrdinalIgnoreCase);

        return new SlotTargets(byId, byName);
    }

    /// <summary>
    /// Checks what the model wrote into one slot.
    /// </summary>
    /// <param name="answer">What the model wrote.</param>
    /// <param name="meaning">What the slot means.</param>
    /// <param name="slot">The slot in the template.</param>
    /// <param name="culture">The culture of the document.</param>
    /// <param name="placements">Where the blocks of the content went so far.</param>
    /// <param name="issue">Why it does not fit, for the model; null when it does.</param>
    /// <param name="valueIssue">The same for whoever tells the user, when the value itself is the reason; null otherwise.</param>
    /// <returns>What goes into the slot; null when it stays unfilled, or when the value does not fit, which the issue tells.</returns>
    private static WordSlotFill? FillOf(FilledSlotAnswer answer, DocumentSlotMeaning meaning, WordOutlineSlot slot, CultureInfo culture, ContentPlacements placements, out string? issue, out SlotValueIssue? valueIssue)
    {
        issue = null;
        valueIssue = null;
        var id = meaning.Id;
        var value = (answer.Value ?? string.Empty).ReplaceLineEndings("\n").Trim();
        var blocks = answer.Blocks ?? [];
        if (meaning.ValueType is DocumentValueType.CONTENT)
        {
            if (value.Length > 0)
            {
                issue = $"The AI wrote a text into the slot {id}, which takes blocks of the content instead.";
                return null;
            }

            if (blocks.Count is 0)
                return null;

            var placed = placements.TryPlace(blocks, $"the slot {id}", true, out issue);
            return placed is null ? null : new WordSlotFill(string.Empty, null, null, placed);
        }

        if (blocks.Count > 0)
        {
            issue = $"The AI put blocks of the content into the slot {id}, which takes a value instead.";
            return null;
        }

        // A slot without a value stays unfilled, as the prompt asks for a value the content does not give:
        if (value.Length is 0)
            return null;

        var fill = FillWithValue(value, meaning, slot, culture, out valueIssue);
        issue = valueIssue?.DescribeForAI();
        return fill;
    }

    /// <summary>
    /// Checks a value for a slot which takes one, and writes it as the slot shows it.
    /// </summary>
    /// <param name="value">The value, which is not empty.</param>
    /// <param name="meaning">What the slot means.</param>
    /// <param name="slot">The slot in the template.</param>
    /// <param name="culture">The culture of the document.</param>
    /// <param name="issue">Why the value does not fit; null when it does.</param>
    /// <returns>What goes into the slot; null when the value does not fit.</returns>
    private static WordSlotFill? FillWithValue(string value, DocumentSlotMeaning meaning, WordOutlineSlot slot, CultureInfo culture, out SlotValueIssue? issue)
    {
        issue = null;
        var id = meaning.Id;
        switch (meaning.ValueType)
        {
            case DocumentValueType.CHECKBOX:
                if (CHECKED.Contains(value, StringComparer.OrdinalIgnoreCase))
                    return new WordSlotFill(string.Empty, true, null, []);

                if (UNCHECKED.Contains(value, StringComparer.OrdinalIgnoreCase))
                    return new WordSlotFill(string.Empty, false, null, []);

                issue = new SlotValueIssue(SlotValueIssueKind.NEITHER_TRUE_NOR_FALSE, id);
                return null;

            case DocumentValueType.DATE:
                if (!DateOnly.TryParseExact(value, ISO_DATE, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    issue = new SlotValueIssue(SlotValueIssueKind.NO_DATE, id);
                    return null;
                }

                // A place too short for the date in full, e.g., a form field of ten characters, takes the short date;
                // the writer refuses a date which fits neither:
                var dateText = WordDates.LongDateOf(date, culture);
                if (slot.MaxLength is { } maxDateLength && dateText.Length > maxDateLength)
                    dateText = date.ToString("d", culture);

                return new WordSlotFill(dateText, null, date, []);

            case DocumentValueType.CHOICE:
                // Models and templates may write the same letter composed or decomposed, e.g., "ä":
                var normalized = value.Normalize(NormalizationForm.FormC);
                var choice = slot.Choices?.FirstOrDefault(candidate => string.Equals(candidate.Trim().Normalize(NormalizationForm.FormC), normalized, StringComparison.OrdinalIgnoreCase));
                if (choice is null && slot.Type is DROPDOWN)
                {
                    issue = new SlotValueIssue(SlotValueIssueKind.NOT_IN_LIST, id);
                    return null;
                }

                value = choice ?? value;
                break;

            case DocumentValueType.TIME:
                if (!TimeOnly.TryParseExact(value, TIME_FORMATS, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                {
                    issue = new SlotValueIssue(SlotValueIssueKind.NO_TIME, id);
                    return null;
                }

                return new WordSlotFill(time.ToString("t", culture), null, null, []);

            case DocumentValueType.LIST:
                value = string.Join('\n', value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                break;

            case DocumentValueType.NUMBER when !value.Any(char.IsDigit):
                issue = new SlotValueIssue(SlotValueIssueKind.NO_NUMBER, id);
                return null;

            case DocumentValueType.TEXT or DocumentValueType.NUMBER:
                value = string.Join(' ', value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                break;

            case DocumentValueType.MULTILINE_TEXT:
                value = string.Join('\n', value.Split('\n').Select(line => line.TrimEnd()));
                break;
        }

        if (slot.MaxLength is { } maxLength && value.Length > maxLength)
        {
            issue = new SlotValueIssue(SlotValueIssueKind.TOO_LONG, id, value.Length, maxLength);
            return null;
        }

        var lines = value.Count(character => character is '\n') + 1;
        var slotLines = slot.Lines ?? 1;
        if (slot.HasFixedLines && lines > slotLines)
        {
            issue = new SlotValueIssue(SlotValueIssueKind.TOO_MANY_LINES, id, lines, slotLines);
            return null;
        }

        return new WordSlotFill(value, null, null, []);
    }

    /// <summary>
    /// Checks what the model put into one region.
    /// </summary>
    /// <returns>What goes into the region; null when it does not fit, which the issue tells.</returns>
    private static WordRegionFill? RegionFillOf(FilledRegionAnswer answer, DocumentRegion region, WordTemplateOutline outline, ContentPlacements placements, out string? issue)
    {
        issue = null;
        var first = outline.Blocks.FindIndex(block => block.Id == region.FirstBlock);
        var last = outline.Blocks.FindIndex(block => block.Id == region.LastBlock);
        if (first < 0 || last < first)
        {
            issue = $"The region {region.Id} names blocks which the template does not have.";
            return null;
        }

        if (region.Kind is DocumentRegionKind.FLOW)
        {
            if (answer.Rows is { Count: > 0 })
            {
                issue = $"The AI wrote rows into the region {region.Id}, which takes blocks of the content instead.";
                return null;
            }

            var placed = placements.TryPlace(answer.Blocks ?? [], $"the region {region.Id}", true, out issue);
            return placed is null ? null : new WordRegionFill(first, last, placed, null);
        }

        if (answer.Blocks is { Count: > 0 })
        {
            issue = $"The AI put blocks of the content into the region {region.Id}, which takes rows of {region.Columns.Count} columns instead, with the blocks in their cells.";
            return null;
        }

        // The blocks of all cells, row by row and from left to right, follow the order of the content, as in any other place:
        var filledRows = new List<List<FilledCellAnswer?>>();
        var ids = new List<string>();
        foreach (var row in answer.Rows ?? [])
        {
            var cells = row ?? [];
            if (cells.Count != region.Columns.Count)
            {
                issue = $"The AI wrote a row of {cells.Count} cells into the region {region.Id}, which has {region.Columns.Count} columns.";
                return null;
            }

            // A row without anything in it says nothing, e.g., one a model wrote for the labels of the columns:
            if (cells.All(cell => cell?.Blocks is not { Count: > 0 } && string.IsNullOrWhiteSpace(cell?.Markdown)))
                continue;

            filledRows.Add(cells);
            foreach (var cell in cells)
                ids.AddRange(cell?.Blocks ?? []);
        }

        var cellBlocks = placements.TryPlace(ids, $"the region {region.Id}", true, out issue);
        if (cellBlocks is null)
            return null;

        var rows = new List<IReadOnlyList<WordCellFill>>();
        var next = 0;
        foreach (var cells in filledRows)
        {
            var row = new List<WordCellFill>();
            foreach (var cell in cells)
            {
                var count = cell?.Blocks?.Count ?? 0;
                row.Add(new WordCellFill(cellBlocks.GetRange(next, count), (cell?.Markdown ?? string.Empty).ReplaceLineEndings("\n").Trim()));
                next += count;
            }

            rows.Add(row);
        }

        return new WordRegionFill(first, last, [], rows, region.HeaderRows, region.FooterRows);
    }

    /// <summary>
    /// Returns the culture of the language of the template, for its dates; that of the user when the template states none.
    /// </summary>
    /// <param name="request">The request, with the outline and the analysis of the template.</param>
    /// <returns>The culture.</returns>
    internal static CultureInfo CultureOf(DocumentTemplateFillingRequest request)
    {
        var tag = request.Structure.Language ?? request.Outline.Language;
        if (string.IsNullOrWhiteSpace(tag))
            return request.Culture;

        try
        {
            return CultureInfo.GetCultureInfo(tag.Trim());
        }
        catch (CultureNotFoundException)
        {
            // The model named the language, or the template states a tag which this system does not know:
            return request.Culture;
        }
    }

    /// <summary>
    /// Whether a region of aligned columns is a single table, which takes the content row by row.
    /// </summary>
    private static bool IsTable(WordTemplateOutline outline, DocumentRegion region) => region.Kind is DocumentRegionKind.ALIGNED_COLUMNS && region.FirstBlock == region.LastBlock && outline.Blocks.FirstOrDefault(block => block.Id == region.FirstBlock)?.Table is not null;

    /// <summary>
    /// Whether a region of aligned columns makes up its section as a whole, from its first block up to its last
    /// one, or up to the paragraph which only ends the section.
    /// </summary>
    private static bool MakesUpItsSection(WordTemplateOutline outline, DocumentRegion region)
    {
        var first = outline.Blocks.FindIndex(block => block.Id == region.FirstBlock);
        var last = outline.Blocks.FindIndex(block => block.Id == region.LastBlock);
        if (first < 0 || last < 0)
            return false;

        var section = outline.Sections.FirstOrDefault(candidate => candidate.Number == outline.Blocks[first].Section);
        if (section is null)
            return false;

        var sectionFirst = outline.Blocks.FindIndex(block => block.Id == section.FirstBlock);
        var sectionLast = outline.Blocks.FindIndex(block => block.Id == section.LastBlock);
        if (first != sectionFirst || sectionLast < 0)
            return false;

        return last == sectionLast || (last == sectionLast - 1 && outline.Blocks[sectionLast].EndsSection);
    }

    /// <summary>
    /// Quotes an ID or a name of the answer in an issue, but nothing else which the model wrote, see ModelAnswerNames.Quote.
    /// </summary>
    /// <remarks>
    /// An issue goes into the log, so it names what went wrong and where, never a value: that would be content.
    /// </remarks>
    private static string Quote(string? text) => ModelAnswerNames.Quote(text);

    /// <summary>
    /// A slot a model may fill: what it means, the slot of the outline which tells what it takes, and the IDs of the
    /// slots its value goes into.
    /// </summary>
    private sealed record SlotTarget(DocumentSlotMeaning Meaning, WordOutlineSlot Slot, IReadOnlyList<string> SlotIds);

    /// <summary>
    /// The slots a model may fill: those the analysis found by their IDs, exactly, and the placeholders by their names,
    /// regardless of letter case.
    /// </summary>
    /// <param name="byId">The slots which the analysis found, by their IDs.</param>
    /// <param name="byName">The placeholders, by their names.</param>
    private sealed class SlotTargets(Dictionary<string, SlotTarget> byId, Dictionary<string, SlotTarget> byName)
    {
        /// <summary>
        /// Finds the slot which an answer names.
        /// </summary>
        /// <param name="id">The ID or name in the answer.</param>
        /// <param name="target">The slot; null when the answer names none to fill.</param>
        public bool TryGetValue(string id, [NotNullWhen(true)] out SlotTarget? target) => byId.TryGetValue(id, out target) || byName.TryGetValue(id, out target);
    }

    /// <summary>
    /// The blocks which a field of an entry takes, while an answer is checked.
    /// </summary>
    /// <param name="Entry">The index of the entry.</param>
    /// <param name="Field">The name of the field.</param>
    /// <param name="Count">How many blocks it takes.</param>
    private sealed record EntryBlocks(int Entry, string Field, int Count);

    /// <summary>
    /// Where the blocks of the content and those written anew go, while an answer is checked.
    /// </summary>
    /// <param name="count">How many blocks the content has.</param>
    private sealed class ContentPlacements(int count)
    {
        /// <summary>
        /// Where each block of the content goes, e.g., "the region R1"; null while it goes nowhere.
        /// </summary>
        private readonly string?[] places = new string?[count];

        /// <summary>
        /// The IDs of the blocks written anew, in the order of the answer.
        /// </summary>
        private readonly List<string> rewrittenIds = [];

        /// <summary>
        /// For each block written anew, the index of the first block of the content it replaces, where it stands in the content.
        /// </summary>
        private readonly List<int> rewrittenPositions = [];

        /// <summary>
        /// Where each block written anew goes; null while it goes nowhere.
        /// </summary>
        private readonly List<string?> rewrittenPlaces = [];

        /// <summary>
        /// The index of the first block which goes nowhere yet; null when every block has its place.
        /// </summary>
        public int? FirstUnplaced => Array.IndexOf(this.places, null) is var index and >= 0 ? index : null;

        /// <summary>
        /// The ID of the first block written anew which goes nowhere yet; null when every one has its place.
        /// </summary>
        public string? FirstUnplacedRewritten => this.rewrittenPlaces.IndexOf(null) is var index and >= 0 ? this.rewrittenIds[index] : null;

        /// <summary>
        /// Takes a block which the model wrote anew, and gives the blocks of the content it replaces their place.
        /// </summary>
        /// <remarks>
        /// Several blocks written anew may replace the same block of the content, e.g., the parts of a table which go
        /// to two regions; any other place for a replaced block is an issue, see TryPlace.
        /// </remarks>
        /// <param name="id">The ID of the block, as the model wrote it.</param>
        /// <param name="replaces">The IDs of the blocks of the content it replaces, as the model wrote them.</param>
        /// <param name="markdown">The Markdown of the block.</param>
        /// <param name="issue">Why the block does not fit; null when it fits.</param>
        /// <returns>True when the block fits.</returns>
        public bool TryAddRewritten(string id, IReadOnlyList<string?> replaces, string markdown, [NotNullWhen(false)] out string? issue)
        {
            issue = null;
            if (!IsRewrittenId(id))
                issue = $"The AI wrote a block anew under \"{Quote(id)}\", which is no ID of the form N1, N2, and so on.";
            else if (this.rewrittenIds.Contains(id, StringComparer.Ordinal))
                issue = $"The AI wrote the block {id} twice.";
            else if (markdown.Length is 0)
                issue = $"The AI wrote the block {id} anew without any text.";
            else if (replaces.Count is 0)
                issue = $"The AI wrote the block {id} anew without naming the blocks of the content it replaces.";

            if (issue is not null)
                return false;

            var indexes = new List<int>();
            foreach (var text in replaces)
            {
                var replaced = text?.Trim() ?? string.Empty;
                if (!this.TryReadId(replaced, out var index))
                {
                    issue = $"The AI named \"{Quote(replaced)}\" for the block {id} which it wrote anew, which is no block of the content.";
                    return false;
                }

                if (indexes.Contains(index))
                {
                    issue = $"The AI named the block {replaced} twice for the block {id} which it wrote anew.";
                    return false;
                }

                indexes.Add(index);
            }

            foreach (var index in indexes)
                this.places[index] ??= $"the block {id} which it wrote anew";

            this.rewrittenIds.Add(id);
            this.rewrittenPositions.Add(indexes.Min());
            this.rewrittenPlaces.Add(null);
            return true;
        }

        /// <summary>
        /// Gives blocks a place, in the order of the content.
        /// </summary>
        /// <param name="ids">The IDs of the blocks, as the model wrote them.</param>
        /// <param name="place">The place, e.g., "the region R1".</param>
        /// <param name="takesRewritten">Whether the place takes blocks written anew, unlike the list of blocks left out.</param>
        /// <param name="issue">Why the blocks cannot go there; null when they can.</param>
        /// <returns>The blocks; null when they cannot go there.</returns>
        public List<WordBlockReference>? TryPlace(IEnumerable<string?> ids, string place, bool takesRewritten, out string? issue)
        {
            issue = null;
            var blocks = new List<WordBlockReference>();
            var positions = new List<int>();
            foreach (var text in ids)
            {
                var id = text?.Trim() ?? string.Empty;
                WordBlockReference block;
                int position;
                string? earlier;
                if (this.rewrittenIds.IndexOf(id) is var rewrittenIndex and >= 0)
                {
                    if (!takesRewritten)
                    {
                        issue = $"The AI named the block {id} for {place}, although it wrote that block anew itself.";
                        return null;
                    }

                    block = WordBlockReference.OfRewritten(rewrittenIndex);
                    position = this.rewrittenPositions[rewrittenIndex];
                    earlier = this.rewrittenPlaces[rewrittenIndex];
                }
                else if (this.TryReadId(id, out var index))
                {
                    block = WordBlockReference.OfContent(index);
                    position = index;
                    earlier = this.places[index];
                }
                else
                {
                    issue = $"The AI named \"{Quote(id)}\" for {place}, which is no block of the content.";
                    return null;
                }

                if (earlier is not null)
                {
                    issue = $"The AI named the block {id} for {place} and for {earlier}.";
                    return null;
                }

                if (blocks.Contains(block))
                {
                    issue = $"The AI named the block {id} twice for {place}.";
                    return null;
                }

                if (positions.Count > 0 && position < positions[^1])
                {
                    issue = $"The AI named the blocks for {place} in another order than the content has.";
                    return null;
                }

                blocks.Add(block);
                positions.Add(position);
            }

            foreach (var block in blocks)
                if (block.IsRewritten)
                    this.rewrittenPlaces[block.Index] = place;
                else
                    this.places[block.Index] = place;

            return blocks;
        }

        private static bool IsRewrittenId(string id) => id.Length >= 2
                                                        && id[0] == REWRITTEN_BLOCK_PREFIX
                                                        && int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                                                        && number >= 1
                                                        && $"{REWRITTEN_BLOCK_PREFIX}{WordNumbers.Write(number)}" == id;

        private bool TryReadId(string id, out int index)
        {
            index = -1;
            if (id.Length < 2 || id[0] is not 'C' || !int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                return false;

            if (number < 1 || number > this.places.Length || ContentBlockIdOf(number - 1) != id)
                return false;

            index = number - 1;
            return true;
        }
    }
}