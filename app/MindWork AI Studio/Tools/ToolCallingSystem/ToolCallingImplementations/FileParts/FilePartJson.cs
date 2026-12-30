using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// Writes a part of a file, or what a search of one found, into the result of a tool, so that the model reads the same fields whichever tool it asked.
/// </summary>
/// <remarks>
/// The tool starts the result with its own fields, such as the path or the ID with which the model names the file, and
/// may add more behind these. In next, the same argument stands in front of the place to go on at, so that the model can
/// pass all of it back as it is.
/// </remarks>
internal static class FilePartJson
{
    /// <summary>
    /// How far behind the start of its line, page, slide, or row a hit may be before the result says how far.
    /// </summary>
    /// <remarks>
    /// A unit can be longer than what a tool returns at once, such as a transcript or a JSON file in a single line. Its
    /// number alone would then lead the model to the start of the unit and not to the hit.
    /// </remarks>
    internal const int FAR_INSIDE_UNIT_CHARACTERS = 1_000;

    /// <summary>
    /// Adds a part of a file: the facts about the file, the content, and where to read on.
    /// </summary>
    /// <param name="description">The result, which holds the fields of the tool so far.</param>
    /// <param name="part">The part, see FilePartReader.</param>
    /// <param name="nextArguments">The arguments with which the model names the file, which next starts with. The result takes this object over, so it has to be a new one.</param>
    public static void AddPart(JsonObject description, FilePartContent part, JsonObject nextArguments)
    {
        AddFacts(description, part.Facts);
        if (part.Facts.Unit.HasUnits)
            description["read"] = new JsonArray([..part.Ranges.Select(DescribeRange)]);

        description["content"] = part.Content;
        if (FilePartFormulas.Describe(part.Formulas) is { } formulas)
            description[FilePartFormulas.FIELD] = formulas;

        AddNext(description, part.Next, nextArguments);
        AddIssues(description, part.Issues);
    }

    /// <summary>
    /// Adds what a search found: the facts about the file, the hits, and where to search on.
    /// </summary>
    /// <param name="description">The result, which holds the fields of the tool so far.</param>
    /// <param name="found">What was found, see FilePhraseSearcher.</param>
    /// <param name="phrases">The phrases searched for, as the model passed them.</param>
    /// <param name="nextArguments">The arguments with which the model names the file, as for AddPart.</param>
    public static void AddHits(JsonObject description, FoundPhrases found, IReadOnlyList<string> phrases, JsonObject nextArguments)
    {
        AddFacts(description, found.Facts);
        if (found.Facts.Unit.HasUnits)
            description["searched"] = new JsonArray([..found.Searched.Select(DescribeRange)]);

        description["hits"] = new JsonArray([..found.Hits.Select(hit => DescribeHit(hit, found.Facts.Unit, phrases))]);
        nextArguments[FilePartArguments.PHRASES_ARGUMENT] = new JsonArray([..phrases.Select(phrase => JsonValue.Create(phrase))]);
        AddNext(description, found.Next, nextArguments);
        AddIssues(description, found.Issues);
    }

    private static void AddFacts(JsonObject description, FileFacts facts)
    {
        description["format"] = facts.Format;
        description["unit"] = FileUnitNames.UnitIdOf(facts.Unit);

        // The number of pages or slides is a fact of the document, and only what its reader knows exactly is told:
        if (facts is { UnitCount: { } pageCount, Unit: FileReadUnit.PAGE })
            description["page_count"] = pageCount;

        if (facts is { UnitCount: { } slideCount, Unit: FileReadUnit.SLIDE })
            description["slide_count"] = slideCount;

        if (facts.SheetNames.Count > 0)
            description["sheets"] = new JsonArray([..facts.SheetNames.Select(sheet => JsonValue.Create(sheet))]);
    }

    private static JsonObject DescribeRange(FilePartRange range)
    {
        var description = new JsonObject();
        if (range.Sheet is { } sheet)
            description[FilePartArguments.SHEET_ARGUMENT] = sheet;

        description[FilePartArguments.FROM_ARGUMENT] = range.From;
        description[FilePartArguments.TO_ARGUMENT] = range.To;
        return description;
    }

    /// <summary>
    /// Writes a hit: where it stands, with the arguments to read there, and its excerpt.
    /// </summary>
    private static JsonObject DescribeHit(FilePhraseHit hit, FileReadUnit unit, IReadOnlyList<string> phrases)
    {
        var description = new JsonObject();
        if (hit.Sheet is { } sheet)
            description[FilePartArguments.SHEET_ARGUMENT] = sheet;

        var isInUnit = unit.HasUnits && hit.Unit is not null;
        if (isInUnit)
            description[FileUnitNames.UnitNameOf(unit)] = hit.Unit;

        if (!isInUnit || hit.Start > FAR_INSIDE_UNIT_CHARACTERS)
            description[FilePartArguments.SKIP_CHARACTERS_ARGUMENT] = hit.Start;

        description["excerpt"] = hit.Excerpt;

        // With a single phrase, every hit holds that one:
        if (phrases.Count > 1)
            description[FilePartArguments.PHRASES_ARGUMENT] = new JsonArray([..hit.PhraseIndexes.Select(index => JsonValue.Create(phrases[index]))]);

        return description;
    }

    private static void AddNext(JsonObject description, FilePartRequest? next, JsonObject nextArguments)
    {
        description["has_more"] = next is not null;
        if (next is null)
            return;

        if (next.Sheet is { } sheet)
            nextArguments[FilePartArguments.SHEET_ARGUMENT] = sheet;

        if (next.From is { } from)
            nextArguments[FilePartArguments.FROM_ARGUMENT] = from;

        if (next.To is { } to)
            nextArguments[FilePartArguments.TO_ARGUMENT] = to;

        if (next.SkipCharacters > 0)
            nextArguments[FilePartArguments.SKIP_CHARACTERS_ARGUMENT] = next.SkipCharacters;

        description["next"] = nextArguments;
    }

    private static void AddIssues(JsonObject description, IReadOnlyList<string> issues)
    {
        if (issues.Count > 0)
            description["issues"] = new JsonArray([..issues.Select(issue => JsonValue.Create(issue))]);
    }
}