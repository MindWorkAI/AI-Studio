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
    /// The place of each entry is named as the argument which starts reading there, so the model passes it on as it is. Where
    /// an entry ends stays out, since the tool takes no end.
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

    private List<JsonObject> EntriesOf(int levels) => [..entries.Where(entry => entry.Level < this.topLevel + levels).Select(this.DescribeEntry)];

    private JsonObject DescribeEntry(FileOutlineEntry entry)
    {
        var description = FileOutlineJson.DescribeEntry(entry, unit);
        description.Remove(FilePartArguments.TO_ARGUMENT);
        return description;
    }

    private static bool Fits(List<JsonObject> shownEntries) => shownEntries.Count <= MAX_ENTRIES && shownEntries.Sum(entry => entry.ToJsonString().Length) <= MAX_CHARACTERS;
}