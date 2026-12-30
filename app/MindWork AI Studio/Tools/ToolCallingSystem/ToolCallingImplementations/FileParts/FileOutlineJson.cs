using System.Text.Json.Nodes;

using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// Writes the entries of the outline of a file into the result of a tool, so that the model reads the same fields whichever
/// tool it asked.
/// </summary>
/// <remarks>
/// How many entries a tool shows, and what it says about a file without any, is up to the tool, as is the place of the
/// entries in its result. RustService.ReadFileOutlineAsync makes the outline and filters its titles.
/// </remarks>
internal static class FileOutlineJson
{
    /// <summary>
    /// How long a title may be. A heading of a Word file may be a whole paragraph, and the outline is to show where things
    /// stand, not what they say.
    /// </summary>
    internal const int MAX_TITLE_CHARACTERS = 300;

    /// <summary>
    /// Writes an entry of the outline for the model.
    /// </summary>
    /// <remarks>
    /// The entries of a workbook are its sheets, named as the arguments for a part take them; all other entries have a
    /// title and a level. Their units are named as those arguments, so the model passes them on as they are.
    /// </remarks>
    /// <param name="entry">The entry.</param>
    /// <param name="unit">What the units of the file count, see FileOutlineResponse.ParsedUnit.</param>
    public static JsonObject DescribeEntry(FileOutlineEntry entry, FileReadUnit unit)
    {
        var description = new JsonObject();
        if (unit is FileReadUnit.ROW)
            description[FilePartArguments.SHEET_ARGUMENT] = entry.Title;
        else
        {
            if (entry.Title.Length > 0)
                description["title"] = Shortened(entry.Title);

            description["level"] = entry.Level;
        }

        if (entry.FirstUnit is { } first)
            description[FilePartArguments.FROM_ARGUMENT] = first;

        if (entry.LastUnit is { } last)
            description[FilePartArguments.TO_ARGUMENT] = last;

        return description;
    }

    /// <summary>
    /// A title of at most MAX_TITLE_CHARACTERS characters, marked by an ellipsis where it was cut.
    /// </summary>
    /// <remarks>
    /// The title passed the prompt injection filter as a whole, so a part of it holds nothing the filter would remove.
    /// </remarks>
    /// <param name="title">The title, as the runtime sent it.</param>
    public static string Shortened(string title)
    {
        if (title.Length <= MAX_TITLE_CHARACTERS)
            return title;

        var length = char.IsLowSurrogate(title[MAX_TITLE_CHARACTERS - 1]) ? MAX_TITLE_CHARACTERS - 2 : MAX_TITLE_CHARACTERS - 1;
        return $"{title[..length].TrimEnd()}…";
    }
}