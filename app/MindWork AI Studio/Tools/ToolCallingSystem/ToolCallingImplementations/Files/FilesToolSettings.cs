using AIStudio.Settings;
using AIStudio.Settings.DataModel;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// The settings which the Files tools share: which folders they reach, and which files they never touch.
/// </summary>
/// <remarks>
/// The tools of the collection keep their settings under one settings owner, FilesToolSettingsFields.OWNER_ID, so the
/// user and the organization set them once for all of them: a file which one tool finds is a file another one may
/// read, and nothing else.
/// </remarks>
/// <param name="SearchScope">Which folders the tools reach.</param>
/// <param name="FixedFolders">The entries of the fixed folders which every chat reaches, with their placeholders, see FolderList; none when only the folders of the chat count.</param>
/// <param name="Exclusions">The parsed list of files and folders the tools never touch.</param>
internal sealed record FilesToolSettings(FileSearchScope SearchScope, IReadOnlyList<string> FixedFolders, IReadOnlyList<string> Exclusions)
{
    internal const string SEARCH_SCOPE_SETTING = "searchScope";
    internal const string FIXED_FOLDERS_SETTING = "fixedFolders";
    internal const string EXCLUSIONS_SETTING = "exclusions";
    internal const string OUTBOUND_DATA_RESTRICTION_SETTING = "outboundDataRestriction";
    internal const string MAX_CHARACTERS_PER_READ_SETTING = "maxCharactersPerRead";
    internal const string IMAGE_READING_SETTING = "imageReading";

    internal const FileSearchScope DEFAULT_SEARCH_SCOPE = FileSearchScope.FIXED_FOLDERS_AND_CHAT_FOLDERS;

    // Most users keep their files in the home folder, so a question such as "Where is my last invoice?" works right away:
    internal const string DEFAULT_FIXED_FOLDERS = FolderList.HOME_FOLDER;

    //
    // Like for internal pages, see ReadWebPageTool: the names of files can tell a lot, e.g., about customers or projects,
    // so a chat which found files searches the web no more, but still reads the pages whose addresses stand in it. The
    // user may choose another level, and an organization locks the setting where it wants one level for everybody:
    //
    internal const OutboundDataRestriction DEFAULT_OUTBOUND_DATA_RESTRICTION = OutboundDataRestriction.ONLY_LINKS_FROM_CHAT;

    // About 12,500 tokens of English prose, which leaves the context windows of today's models room for several parts:
    internal const int DEFAULT_MAX_CHARACTERS_PER_READ = 50_000;

    // The model of the chat gets the filtered description of an image only, never the image, see ImageReading:
    internal const ImageReading DEFAULT_IMAGE_READING = ImageReading.ON;

    // A smaller part would cut most pages apart:
    internal const int LOWEST_MAX_CHARACTERS_PER_READ = 1_000;

    // All tool results of an answer share this budget, so a larger part would end the tool calls of the answer at once:
    internal const int HIGHEST_MAX_CHARACTERS_PER_READ = ToolSelectionRules.MAX_TOOL_RESULT_CHARACTERS;

    /// <summary>
    /// Whether the home folder of the user is the one and only fixed folder, as by default.
    /// </summary>
    public bool SearchesOnlyTheHomeFolder => this.FixedFolders is [FolderList.HOME_FOLDER];

    /// <summary>
    /// Reads the settings which decide which folders the tools reach.
    /// </summary>
    /// <param name="settingsValues">The values of the settings of the tools.</param>
    internal static FilesToolSettings Read(IReadOnlyDictionary<string, string> settingsValues)
    {
        var searchScope = ReadSearchScope(settingsValues.GetValueOrDefault(SEARCH_SCOPE_SETTING));
        var fixedFolders = searchScope is FileSearchScope.FIXED_FOLDERS_AND_CHAT_FOLDERS ? ReadFixedFolders(settingsValues) : [];
        return new(searchScope, fixedFolders, ReadExclusions(settingsValues));
    }

    /// <summary>
    /// Loads the settings which decide which folders the tools reach, as the user and the organization set them right now.
    /// </summary>
    /// <remarks>
    /// For the places outside of a tool call which show or take folders, such as the tool selection of a chat. Without
    /// the tool, e.g., while the registry is rebuilt, the defaults count.
    /// </remarks>
    /// <param name="toolRegistry">The registry, for the definition of a tool which declares the settings.</param>
    /// <param name="toolSettingsService">The service which keeps the settings of the tools.</param>
    internal static async Task<FilesToolSettings> LoadAsync(ToolRegistry toolRegistry, ToolSettingsService toolSettingsService)
    {
        var definition = toolRegistry.GetDefinition(ToolSelectionRules.FIND_FILES_TOOL_ID);
        return Read(definition is null ? new Dictionary<string, string>() : await toolSettingsService.GetSettingsAsync(definition));
    }

    /// <summary>
    /// Reads the search scope, or the default for a value which was never set.
    /// </summary>
    /// <remarks>
    /// A misspelled value never gets here: it keeps the tools from running, see FilesToolSettingsFields.Validate.
    /// </remarks>
    /// <param name="configuredValue">The stored value.</param>
    internal static FileSearchScope ReadSearchScope(string? configuredValue) => FileSearchScope.TryParseName(configuredValue, out var searchScope) ? searchScope : DEFAULT_SEARCH_SCOPE;

    /// <summary>
    /// Reads the entries of the fixed folders, or the default while they were never set.
    /// </summary>
    /// <param name="settingsValues">The values of the settings of the tools.</param>
    /// <returns>The entries with their placeholders, see FolderList.Parse; FolderList.Resolve finds their folders.</returns>
    internal static string[] ReadFixedFolders(IReadOnlyDictionary<string, string> settingsValues) => ToolSettingsValueParser.ReadFolderList(settingsValues, FIXED_FOLDERS_SETTING, DEFAULT_FIXED_FOLDERS);

    /// <summary>
    /// Reads the exclusion list, or the default list while it was never set.
    /// </summary>
    /// <param name="settingsValues">The values of the settings of the tools.</param>
    /// <returns>The parsed list, see FileExclusions.Parse.</returns>
    internal static string[] ReadExclusions(IReadOnlyDictionary<string, string> settingsValues) => ToolSettingsValueParser.ReadFileExclusions(settingsValues, EXCLUSIONS_SETTING, FileExclusions.DEFAULT_PATTERNS);

    /// <summary>
    /// Reads how many characters of a file a tool reads at most in one call, or the default while it was never set.
    /// </summary>
    /// <remarks>
    /// A value outside of the allowed range never gets here: it keeps the tools from running, see
    /// FilesToolSettingsFields.Validate. The range still holds, so that no value can make a part larger than all tool
    /// results of an answer may be together.
    /// </remarks>
    /// <param name="settingsValues">The values of the settings of the tools.</param>
    internal static int ReadMaxCharactersPerRead(IReadOnlyDictionary<string, string> settingsValues) =>
        Math.Clamp(ToolSettingsValueParser.ReadOptionalPositiveInt(settingsValues, MAX_CHARACTERS_PER_READ_SETTING) ?? DEFAULT_MAX_CHARACTERS_PER_READ, LOWEST_MAX_CHARACTERS_PER_READ, HIGHEST_MAX_CHARACTERS_PER_READ);

    /// <summary>
    /// Reads whether the tools may read images.
    /// </summary>
    /// <remarks>
    /// An unset value reads as the default. Anything else that is not the name of a choice reads as OFF, because an
    /// organization which misspelled the value most likely meant to change the default. The configuration check reports
    /// such a value anyway and keeps the tools out of use until somebody corrects it.
    /// </remarks>
    /// <param name="configuredValue">The stored value.</param>
    internal static ImageReading ReadImageReading(string? configuredValue)
    {
        if (string.IsNullOrWhiteSpace(configuredValue))
            return DEFAULT_IMAGE_READING;

        return ImageReading.TryParseName(configuredValue, out var imageReading) ? imageReading : ImageReading.OFF;
    }

    /// <summary>
    /// Reads the level a chat is restricted to once the tools brought the names or the content of files into it.
    /// </summary>
    /// <remarks>
    /// An unset value reads as the default. Anything else that is not the name of a level reads as the strictest one,
    /// because a level guessed too loosely would let the names of files out. The configuration check reports such a
    /// value anyway and keeps the tools out of use until somebody corrects it.
    /// </remarks>
    /// <param name="configuredValue">The stored value.</param>
    internal static OutboundDataRestriction ReadOutboundDataRestriction(string? configuredValue)
    {
        if (string.IsNullOrWhiteSpace(configuredValue))
            return DEFAULT_OUTBOUND_DATA_RESTRICTION;

        return OutboundDataRestriction.TryParseName(configuredValue, out var restriction) ? restriction : OutboundDataRestriction.ONLY_CONFIGURED_SERVICES;
    }
}