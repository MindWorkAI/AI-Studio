using System.Text.Json.Nodes;

using AIStudio.Chat;
using AIStudio.Tools.FileReading;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// The sections of a paper: what a model reads about them, and in which one a passage stands.
/// </summary>
/// <param name="entries">The headings of the paper, or the bookmarks of its PDF file, filtered for prompt injections.</param>
/// <param name="unit">What the places of the entries count.</param>
/// <param name="hasMore">Whether the paper has more entries than these.</param>
internal sealed class PaperOutline(IReadOnlyList<FileOutlineEntry> entries, FileReadUnit unit, bool hasMore)
{
    /// <summary>
    /// The outline of a paper which has none.
    /// </summary>
    public static readonly PaperOutline NONE = new([], FileReadUnit.LINE, false);

    /// <summary>
    /// How many levels a model reads: the sections, and two levels below them.
    /// </summary>
    private const int MAX_LEVELS = 3;

    /// <summary>
    /// How many levels a model reads of a paper with many sections, such as a thesis.
    /// </summary>
    private const int MAX_LEVELS_OF_A_LONG_OUTLINE = 2;

    /// <summary>
    /// How many entries a model reads.
    /// </summary>
    internal const int MAX_ENTRIES = 60;

    /// <summary>
    /// How many characters the entries take, as they stand in the result.
    /// </summary>
    internal const int MAX_CHARACTERS = 4_000;

    /// <summary>
    /// How much of a title names the section of a passage to the user.
    /// </summary>
    private const int MAX_SECTION_CHARACTERS = 100;

    /// <summary>
    /// The top level, which is not always the first one: the headings of a converted page may start at the second.
    /// </summary>
    private readonly int topLevel = entries.Count > 0 ? entries.Min(entry => entry.Level) : 1;

    /// <summary>
    /// Writes the outline into the result of a tool.
    /// </summary>
    /// <remarks>
    /// The places of each entry are named as the arguments which read it, so the model passes them on as they are.
    /// </remarks>
    /// <param name="description">The result.</param>
    public void AddTo(JsonObject description)
    {
        var shownEntries = this.EntriesOf(MAX_LEVELS);
        var isShortened = hasMore;
        if (!Fits(shownEntries))
        {
            shownEntries = this.EntriesOf(MAX_LEVELS_OF_A_LONG_OUTLINE);
            while (!Fits(shownEntries))
            {
                shownEntries.RemoveAt(shownEntries.Count - 1);
                isShortened = true;
            }
        }

        if (shownEntries.Count is 0)
            return;

        description["outline"] = new JsonArray([..shownEntries]);
        if (isShortened)
            description["outline_has_more"] = true;
    }

    /// <summary>
    /// Names the section which a range of the paper is from, for the user.
    /// </summary>
    /// <param name="range">The range.</param>
    /// <returns>The title of the section, or those of the first and the last one, or null when the paper names none.</returns>
    public string? SectionOf(FilePartRange range)
    {
        var first = this.FindEntry(range.From);
        var last = this.FindEntry(range.To);
        if (first is null || last is null || first == last)
            return (first ?? last)?.Title.Shorten(MAX_SECTION_CHARACTERS);

        return $"{first.Title.Shorten(MAX_SECTION_CHARACTERS)} – {last.Title.Shorten(MAX_SECTION_CHARACTERS)}";
    }

    /// <summary>
    /// The last entry of the levels a model reads which starts at a place or in front of it. In front of the first section, any
    /// heading has to do, such as that of the abstract.
    /// </summary>
    private FileOutlineEntry? FindEntry(int place)
    {
        var entriesUpToPlace = entries.Where(entry => entry.FirstUnit <= place && entry.Title.Length > 0).ToList();
        return entriesUpToPlace.LastOrDefault(entry => entry.Level < this.topLevel + MAX_LEVELS) ?? entriesUpToPlace.LastOrDefault();
    }

    private List<JsonObject> EntriesOf(int levels)
    {
        var descriptions = new List<JsonObject>();
        for (var index = 0; index < entries.Count; index++)
        {
            if (entries[index].Level >= this.topLevel + levels)
                continue;

            var description = FileOutlineJson.DescribeEntry(entries[index], unit);
            if (this.FindEnd(index) is { } end)
                description[FilePartArguments.TO_ARGUMENT] = end;

            descriptions.Add(description);
        }

        return descriptions;
    }

    /// <summary>
    /// Finds the last line or page of a section with everything below it, or returns null when no other section follows.
    /// </summary>
    /// <remarks>
    /// A heading tells only where its section starts, so the section ends where the next one of its level, or of a higher one,
    /// starts. That one may start in the middle of a page, which then belongs to both.
    /// </remarks>
    private int? FindEnd(int index)
    {
        var entry = entries[index];
        for (var nextIndex = index + 1; nextIndex < entries.Count; nextIndex++)
        {
            // The bookmarks of a PDF file may lead anywhere, also back:
            if (entries[nextIndex] is { FirstUnit: { } next } nextEntry && nextEntry.Level <= entry.Level && next >= entry.FirstUnit)
                return unit is FileReadUnit.PAGE ? next : Math.Max(next - 1, entry.FirstUnit.Value);
        }

        return null;
    }

    private static bool Fits(List<JsonObject> shownEntries) => shownEntries.Count <= MAX_ENTRIES && shownEntries.Sum(entry => entry.ToJsonString().Length) <= MAX_CHARACTERS;
}