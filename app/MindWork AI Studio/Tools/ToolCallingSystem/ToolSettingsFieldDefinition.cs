using System.Text.Json.Serialization;

namespace AIStudio.Tools.ToolCallingSystem;

public sealed class ToolSettingsFieldDefinition
{
    public string Type { get; init; } = "string";

    public string Title { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    [JsonPropertyName("enum")]
    public List<string> EnumValues { get; init; } = [];

    /// <summary>
    /// Name of a list of options the app maintains, as an alternative to spelling them out in
    /// the enum field. See the tool settings option sources for the available names.
    /// </summary>
    /// <remarks>
    /// Use this for values the app already knows, such as languages: it keeps the list in one
    /// place and gives the user readable names instead of raw values. Mutually exclusive with
    /// the enum field.
    /// </remarks>
    public string OptionSource { get; init; } = string.Empty;

    public bool Secret { get; init; }

    /// <summary>
    /// Whether the field holds an API key, which is always a secret as well.
    /// </summary>
    /// <remarks>
    /// An API key goes into an HTTP header, which carries nothing but ASCII. The settings dialog
    /// therefore checks what the user enters there. Settings validation leaves the key alone on
    /// purpose, since it decides whether the tool is offered at all: a key which was stored before,
    /// or which the organization provides, would switch off the whole tool without a word. The
    /// tool checks a stored key again before sending it.
    /// </remarks>
    public bool IsAPIKey { get; init; }

    /// <summary>
    /// Whether the field holds a list of excluded files and folders, in the syntax of FileExclusions.
    /// </summary>
    /// <remarks>
    /// The settings dialog shows the exclusion editor of the folder-based features for it, filled with
    /// the default of the tool while the field was never set. Unlike other fields, an empty value is
    /// not the default: a list saved empty excludes nothing beyond what is always left out. Read the
    /// value with ToolSettingsValueParser.ReadFileExclusions, which keeps both apart.<br/><br/>
    /// Settings validation checks the list, so that a broken list, e.g., from a configuration plugin,
    /// keeps the tool from running instead of letting it run without some of its exclusions.
    /// </remarks>
    public bool IsFileExclusionList { get; init; }

    /// <summary>
    /// Whether the field holds a list of folders, in the syntax of FolderList.
    /// </summary>
    /// <remarks>
    /// The settings dialog shows the folder list editor for it, which adds folders through the folder dialog of
    /// the system and shows what a placeholder such as ~ or %USERPROFILE% stands for on this computer. As with a
    /// list of excluded files and folders, the editor is filled with the default of the tool while the field was
    /// never set, and a list saved empty stays empty. Read the value with ToolSettingsValueParser.ReadFolderList,
    /// which keeps both apart, and find the folders with FolderList.Resolve.<br/><br/>
    /// Settings validation checks the list, so that an entry which names no folder by its full path, e.g., from a
    /// configuration plugin, keeps the tool from running. A full path of another system, such as C:\Data on a Mac,
    /// passes, since an organization may write one list for all of its computers: it names no folder there.
    /// </remarks>
    public bool IsFolderList { get; init; }

    /// <summary>
    /// Whether the field holds exactly one folder, written like an entry of a folder list, see FolderList.
    /// </summary>
    /// <remarks>
    /// The settings dialog shows the folder editor for it, which works as the one for a list. Unlike there, an empty
    /// value stands for the default of the tool, and the editor shows the default without filling it in: a tool needs its
    /// folder, so there is nothing an empty value could mean otherwise, and the default may lie elsewhere on every
    /// computer, e.g., in the documents folder. Find the folder with FolderList.Resolve.<br/><br/>
    /// Settings validation checks the entry as it checks those of a list, so that a broken one, or a second one, keeps the
    /// tool from running.
    /// </remarks>
    public bool IsFolder { get; init; }

    /// <summary>
    /// Name of the group this field belongs to, or empty when it stands on its own.
    /// </summary>
    /// <remarks>
    /// The fields of one group are rendered together, under a heading the implementation
    /// translates and next to whatever links it offers for them. Use it when a tool
    /// configures several separate things that each need a few fields, such as one search
    /// backend per group. A tool with a handful of settings that all belong to it needs no
    /// groups at all.
    /// </remarks>
    public string Group { get; init; } = string.Empty;

    /// <summary>
    /// The values and names to offer for this field, from whichever way it declares them.
    /// </summary>
    public IReadOnlyList<ToolSettingsOption> GetOptions() => string.IsNullOrWhiteSpace(this.OptionSource)
        ? this.EnumValues.Select(value => new ToolSettingsOption(value, value)).ToList()
        : ToolSettingsOptionSources.Resolve(this.OptionSource);
}