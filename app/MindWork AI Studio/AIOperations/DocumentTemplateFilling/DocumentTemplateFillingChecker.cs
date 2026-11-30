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
/// block of the content goes to exactly one place or is left out for a reason. Anything else is no usable answer,
/// rather than a plan which would let an export lose content or overwrite the wrong part of a template. The
/// writer then trusts the plan and checks only what the opened document itself tells, before its first change.
/// </remarks>
internal static class DocumentTemplateFillingChecker
{
    /// <summary>
    /// The form of a date in an answer.
    /// </summary>
    internal const string ISO_DATE = "yyyy-MM-dd";

    /// <summary>
    /// How many characters of a text of the model an issue quotes at most.
    /// </summary>
    private const int MAX_QUOTE_LENGTH = 40;

    /// <summary>
    /// The type of a list in the outline which takes only one of its entries, unlike a combo box.
    /// </summary>
    private const string DROPDOWN = "dropdown";

    private const string PLACE_OF_OMITTED_BLOCKS = "the list of blocks left out";

    private static readonly string[] CHECKED = ["true", "checked", "yes"];

    private static readonly string[] UNCHECKED = ["false", "unchecked", "no"];

    /// <summary>
    /// Returns the ID of a block of the content, e.g., "C1" for the first one.
    /// </summary>
    /// <param name="index">The index of the block, starting with 0.</param>
    public static string ContentBlockIdOf(int index) => $"C{WordNumbers.Write(index + 1)}";

    /// <summary>
    /// Returns the slots a model may fill: those which hold a value that differs from document to document.
    /// </summary>
    /// <param name="structure">What the places of the template mean.</param>
    public static List<DocumentSlotMeaning> FillableSlotsOf(DocumentStructure structure) => structure.Slots.Where(slot => slot.Role is DocumentSlotRole.VALUE).ToList();

    /// <summary>
    /// Returns the regions a model may fill: every region in which the content runs as it comes, and aligned
    /// columns which make up their section as a whole.
    /// </summary>
    /// <remarks>
    /// AI Studio writes aligned columns as a table over the whole width of the text, in place of the columns of
    /// their section. Columns which share their section with other text stay as they are.
    /// </remarks>
    /// <param name="outline">The outline of the template.</param>
    /// <param name="structure">What the parts of the template mean.</param>
    public static List<DocumentRegion> FillableRegionsOf(WordTemplateOutline outline, DocumentStructure structure) => structure.Regions.Where(region => region.Kind is DocumentRegionKind.FLOW || MakesUpItsSection(outline, region)).ToList();

    /// <summary>
    /// Checks an answer against the template and the content, and turns it into a plan.
    /// </summary>
    /// <param name="reply">The answer of the model.</param>
    /// <param name="request">The request the model answered.</param>
    /// <returns>The result, with IsAnswered being false when the answer is not usable.</returns>
    public static DocumentTemplateFillingResult Check(DocumentTemplateFillingAnswer reply, DocumentTemplateFillingRequest request)
    {
        var outlineSlots = request.Outline.Slots.ToDictionary(slot => slot.Id, StringComparer.Ordinal);
        var meanings = FillableSlotsOf(request.Structure).ToDictionary(slot => slot.Id, StringComparer.Ordinal);
        var placements = new ContentPlacements(request.ContentBlocks.Count);
        var culture = CultureOf(request);

        //
        // The slots:
        //
        var slots = new Dictionary<string, WordSlotFill>(StringComparer.Ordinal);
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in reply.Values ?? [])
        {
            var id = value.Slot?.Trim() ?? string.Empty;
            if (!meanings.TryGetValue(id, out var meaning) || !outlineSlots.TryGetValue(id, out var slot))
                return DocumentTemplateFillingResult.NotAnswered($"The AI filled \"{Quote(id)}\", which is no slot of the template to fill.");

            if (!named.Add(id))
                return DocumentTemplateFillingResult.NotAnswered($"The AI filled the slot {id} twice.");

            var fill = FillOf(value, meaning, slot, culture, placements, out var issue);
            if (issue is not null)
                return DocumentTemplateFillingResult.NotAnswered(issue);

            if (fill is not null)
                slots[id] = fill;
        }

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
        // The blocks left out:
        //
        var hasValues = slots.Values.Any(fill => fill.Blocks.Count is 0);
        var hasRows = regions.Values.Any(fill => fill.Rows is { Count: > 0 });
        foreach (var omitted in reply.Omitted ?? [])
        {
            var id = omitted.Block?.Trim() ?? string.Empty;
            if (!ModelAnswerNames.TryRead<ContentOmission>(omitted.Reason, out var reason))
                return DocumentTemplateFillingResult.NotAnswered($"The AI left out \"{Quote(id)}\" for the unknown reason \"{Quote(omitted.Reason)}\".");

            if (reason is ContentOmission.IN_SLOT && !hasValues)
                return DocumentTemplateFillingResult.NotAnswered($"The AI left out {Quote(id)} because a slot holds it, but filled no slot with a value.");

            if (reason is ContentOmission.IN_COLUMNS && !hasRows)
                return DocumentTemplateFillingResult.NotAnswered($"The AI left out {Quote(id)} because aligned columns hold it, but wrote no rows.");

            if (placements.TryPlace([id], PLACE_OF_OMITTED_BLOCKS, out var issue) is null)
                return DocumentTemplateFillingResult.NotAnswered(issue ?? $"The AI left out \"{Quote(id)}\", which is no block of the content.");
        }

        if (placements.FirstUnplaced is { } unplaced)
            return DocumentTemplateFillingResult.NotAnswered($"The AI neither placed nor left out the block {ContentBlockIdOf(unplaced)}.");

        if (request.ContentBlocks.Count > 0 && slots.Count is 0 && regions.Values.All(fill => fill.Blocks.Count is 0 && fill.Rows is not { Count: > 0 }))
            return DocumentTemplateFillingResult.NotAnswered("The AI put nothing of the content into the template.");

        var unfilled = request.Structure.Slots
            .Where(meaning => meaning.Role is DocumentSlotRole.SAMPLE || (meaning.Role is DocumentSlotRole.VALUE && !slots.ContainsKey(meaning.Id)))
            .Select(meaning => meaning.Id)
            .ToList();

        return new(true, string.Empty, new WordFillPlan(slots, regions, unfilled));
    }

    /// <summary>
    /// Checks what the model wrote into one slot.
    /// </summary>
    /// <returns>What goes into the slot; null when it stays unfilled, or when the value does not fit, which the issue tells.</returns>
    private static WordSlotFill? FillOf(FilledSlotAnswer answer, DocumentSlotMeaning meaning, WordOutlineSlot slot, CultureInfo culture, ContentPlacements placements, out string? issue)
    {
        issue = null;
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

            var indexes = placements.TryPlace(blocks, $"the slot {id}", out issue);
            return indexes is null ? null : new WordSlotFill(string.Empty, null, null, indexes);
        }

        if (blocks.Count > 0)
        {
            issue = $"The AI put blocks of the content into the slot {id}, which takes a value instead.";
            return null;
        }

        // A slot without a value stays unfilled, as the prompt asks for a value the content does not give:
        if (value.Length is 0)
            return null;

        switch (meaning.ValueType)
        {
            case DocumentValueType.CHECKBOX:
                if (CHECKED.Contains(value, StringComparer.OrdinalIgnoreCase))
                    return new WordSlotFill(string.Empty, true, null, []);

                if (UNCHECKED.Contains(value, StringComparer.OrdinalIgnoreCase))
                    return new WordSlotFill(string.Empty, false, null, []);

                issue = $"The AI gave the check box {id} the value \"{Quote(value)}\" instead of true or false.";
                return null;

            case DocumentValueType.DATE:
                if (!DateOnly.TryParseExact(value, ISO_DATE, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    issue = $"The AI gave the slot {id} the date \"{Quote(value)}\", which is not of the form YYYY-MM-DD.";
                    return null;
                }

                return new WordSlotFill(WordDates.LongDateOf(date, culture), null, date, []);

            case DocumentValueType.CHOICE:
                // Models and templates may write the same letter composed or decomposed, e.g., "ä":
                var normalized = value.Normalize(NormalizationForm.FormC);
                var choice = slot.Choices?.FirstOrDefault(candidate => string.Equals(candidate.Trim().Normalize(NormalizationForm.FormC), normalized, StringComparison.OrdinalIgnoreCase));
                if (choice is null && slot.Type is DROPDOWN)
                {
                    issue = $"The AI chose \"{Quote(value)}\" for the slot {id}, which its list does not offer.";
                    return null;
                }

                value = choice ?? value;
                break;

            case DocumentValueType.NUMBER when !value.Any(char.IsDigit):
                issue = $"The AI gave the slot {id} the number \"{Quote(value)}\", which holds no digit.";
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
            issue = $"The AI wrote {value.Length} characters into the slot {id}, which takes {maxLength} at most.";
            return null;
        }

        var lines = value.Count(character => character is '\n') + 1;
        var slotLines = slot.Lines ?? 1;
        if (slot.HasFixedLines && lines > slotLines)
        {
            issue = $"The AI wrote {lines} lines into the slot {id}, which has room for {slotLines} only.";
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

            var indexes = placements.TryPlace(answer.Blocks ?? [], $"the region {region.Id}", out issue);
            return indexes is null ? null : new WordRegionFill(first, last, indexes, null);
        }

        if (answer.Blocks is { Count: > 0 })
        {
            issue = $"The AI put blocks of the content into the region {region.Id}, which takes rows of {region.Columns.Count} columns instead.";
            return null;
        }

        var rows = new List<IReadOnlyList<string>>();
        foreach (var row in answer.Rows ?? [])
        {
            var cells = row ?? [];
            if (cells.Count != region.Columns.Count)
            {
                issue = $"The AI wrote a row of {cells.Count} cells into the region {region.Id}, which has {region.Columns.Count} columns.";
                return null;
            }

            rows.Add(cells.Select(cell => (cell ?? string.Empty).ReplaceLineEndings("\n").Trim()).ToList());
        }

        return new WordRegionFill(first, last, [], rows);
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

    private static string Quote(string? text) => text is null ? string.Empty : WordOutlineText.Shorten(text, MAX_QUOTE_LENGTH) ?? string.Empty;

    /// <summary>
    /// Where the blocks of the content go, while an answer is checked.
    /// </summary>
    /// <param name="count">How many blocks the content has.</param>
    private sealed class ContentPlacements(int count)
    {
        private readonly string?[] places = new string?[count];

        /// <summary>
        /// The index of the first block which goes nowhere yet; null when every block has its place.
        /// </summary>
        public int? FirstUnplaced => Array.IndexOf(this.places, null) is var index and >= 0 ? index : null;

        /// <summary>
        /// Gives blocks a place, in the order of the content.
        /// </summary>
        /// <param name="ids">The IDs of the blocks, as the model wrote them.</param>
        /// <param name="place">The place, e.g., "the region R1".</param>
        /// <param name="issue">Why the blocks cannot go there; null when they can.</param>
        /// <returns>The indexes of the blocks; null when they cannot go there.</returns>
        public List<int>? TryPlace(IEnumerable<string?> ids, string place, out string? issue)
        {
            issue = null;
            var indexes = new List<int>();
            foreach (var text in ids)
            {
                var id = text?.Trim() ?? string.Empty;
                if (!this.TryReadId(id, out var index))
                {
                    issue = $"The AI named \"{Quote(id)}\" for {place}, which is no block of the content.";
                    return null;
                }

                if (this.places[index] is { } earlier)
                {
                    issue = $"The AI named the block {id} for {place} and for {earlier}.";
                    return null;
                }

                if (indexes.Contains(index))
                {
                    issue = $"The AI named the block {id} twice for {place}.";
                    return null;
                }

                if (indexes.Count > 0 && index < indexes[^1])
                {
                    issue = $"The AI named the blocks for {place} in another order than the content has.";
                    return null;
                }

                indexes.Add(index);
            }

            foreach (var index in indexes)
                this.places[index] = place;

            return indexes;
        }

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