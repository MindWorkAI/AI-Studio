using AIStudio.Settings.DataModel;
using AIStudio.Tools.PluginSystem;

using static AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files.FilesToolSettings;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// The fields of the settings which every Files tool declares alike, together with their texts and checks.
/// </summary>
/// <remarks>
/// The tools share the settings owner OWNER_ID, so each field holds one value for all of them, which the settings
/// dialog shows once and an organization addresses once, e.g., as "files.searchScope". Each tool declares the fields
/// through AddTo and answers for them through the methods below, so that no tool labels, checks, or defaults a field
/// otherwise than the others.
/// </remarks>
internal static class FilesToolSettingsFields
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FilesToolSettingsFields).Namespace, nameof(FilesToolSettingsFields));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(FilesToolSettingsFields).Namespace, nameof(FilesToolSettingsFields));

    /// <summary>
    /// The settings owner of the Files tools, see ToolDefinition.SettingsOwnerId.
    /// </summary>
    internal const string OWNER_ID = "files";

    /// <summary>
    /// Adds the shared fields to the settings of a tool.
    /// </summary>
    /// <param name="builder">The settings of the tool, as far as they are built.</param>
    internal static ToolSettingsSchemaBuilder AddTo(ToolSettingsSchemaBuilder builder) => builder
        .OptionalChoice(SEARCH_SCOPE_SETTING, ToolSettingsOptionSources.FILE_SEARCH_SCOPE)
        .OptionalFolderList(FIXED_FOLDERS_SETTING)
        .OptionalFileExclusions(EXCLUSIONS_SETTING)
        .OptionalChoice(OUTBOUND_DATA_RESTRICTION_SETTING, ToolSettingsOptionSources.OUTBOUND_DATA_RESTRICTION);

    /// <summary>
    /// The label of a shared field, or null for a field of the tool's own.
    /// </summary>
    internal static string? GetLabel(string fieldName) => fieldName switch
    {
        SEARCH_SCOPE_SETTING => TB("Folders to Search"),
        FIXED_FOLDERS_SETTING => TB("Fixed Folders"),
        EXCLUSIONS_SETTING => TB("Excluded Files and Folders"),
        OUTBOUND_DATA_RESTRICTION_SETTING => TB("Where a chat may send data after the AI found files"),
        _ => null
    };

    /// <summary>
    /// The description of a shared field, or null for a field of the tool's own.
    /// </summary>
    internal static string? GetDescription(string fieldName) => fieldName switch
    {
        SEARCH_SCOPE_SETTING => OperatingSystem.IsMacOS()
            ? $"{TA("(Optional) Which folders the AI may search. By default, it searches the fixed folders below, which are your home folder unless you change them, together with the folders you choose in the chat, e.g., a drive outside of your home folder. You can also limit it to the folders you choose in the chat. Either way, you confirm every search before it runs.")} {TA("macOS asks once for access to your Desktop, Documents, and Downloads folders when the AI searches them for the first time.")}"
            : TA("(Optional) Which folders the AI may search. By default, it searches the fixed folders below, which are your home folder unless you change them, together with the folders you choose in the chat, e.g., a drive outside of your home folder. You can also limit it to the folders you choose in the chat. Either way, you confirm every search before it runs."),

        FIXED_FOLDERS_SETTING => OperatingSystem.IsLinux()
            ? $"{TA("(Optional) The folders the AI may search in every chat, next to the folders you choose there. By default, this is your home folder, the folder of your user account, e.g., /Users/<name> on a Mac, C:\\Users\\<name> on Windows, or /home/<name> on Linux. Remove it when it holds nothing to search, e.g., because it is synchronized with a server, and add the folders which hold your files instead, through the folder dialog or by dropping them here. Your organization may name folders by variables of your system, such as %USERPROFILE%\\Documents; below such an entry, AI Studio shows which folder it stands for on this computer.")} {TA("When you use AI Studio as a Flatpak, it can read a folder outside of your home folder only when you add it through the folder dialog.")}"
            : TA("(Optional) The folders the AI may search in every chat, next to the folders you choose there. By default, this is your home folder, the folder of your user account, e.g., /Users/<name> on a Mac, C:\\Users\\<name> on Windows, or /home/<name> on Linux. Remove it when it holds nothing to search, e.g., because it is synchronized with a server, and add the folders which hold your files instead, through the folder dialog or by dropping them here. Your organization may name folders by variables of your system, such as %USERPROFILE%\\Documents; below such an entry, AI Studio shows which folder it stands for on this computer."),

        EXCLUSIONS_SETTING => TA("(Optional) Files and folders the AI never finds, also not in a folder you choose in the chat. For example, *finances* leaves out every file whose name contains 'finances', and *finances*/ every such folder with everything inside it. Hidden files and folders are never searched either."),
        OUTBOUND_DATA_RESTRICTION_SETTING => string.Format(TA("(Optional) The names of your files can tell a lot, e.g., about your customers, projects, or health. Once the AI found files, a web search or a web address chosen by the AI could carry their names to third parties. This setting decides what the chat may still use afterwards. With '{0}', the default, the chat does not search the web, but it still reads web pages whose addresses stand in the chat. With '{1}', it uses only the services configured in AI Studio, such as your Confluence wiki. With '{2}', every tool stays available. A change applies to searches run later; a chat keeps the level it had when the AI found files."), OutboundDataRestriction.ONLY_LINKS_FROM_CHAT.Name, OutboundDataRestriction.ONLY_CONFIGURED_SERVICES.Name, OutboundDataRestriction.UNRESTRICTED.Name),
        _ => null
    };

    /// <summary>
    /// The value which applies while a shared field is empty, or null for a field of the tool's own.
    /// </summary>
    internal static string? GetDefaultValue(string fieldName) => fieldName switch
    {
        SEARCH_SCOPE_SETTING => DEFAULT_SEARCH_SCOPE.ToString(),
        FIXED_FOLDERS_SETTING => DEFAULT_FIXED_FOLDERS,
        OUTBOUND_DATA_RESTRICTION_SETTING => DEFAULT_OUTBOUND_DATA_RESTRICTION.ToString(),
        EXCLUSIONS_SETTING => FileExclusions.DEFAULT_PATTERNS,
        _ => null
    };

    /// <summary>
    /// Whether a field shows: the fixed folders count only while the search scope takes them in.
    /// </summary>
    internal static bool IsVisible(string fieldName, IReadOnlyDictionary<string, string> settingsValues) => fieldName switch
    {
        FIXED_FOLDERS_SETTING => ReadSearchScope(settingsValues.GetValueOrDefault(SEARCH_SCOPE_SETTING)) is FileSearchScope.FIXED_FOLDERS_AND_CHAT_FOLDERS,
        _ => true
    };

    /// <summary>
    /// Names each fixed folder which no tool reaches on this computer, e.g., C:\_Data on a Mac, or a folder the exclusion
    /// list leaves out.
    /// </summary>
    /// <remarks>
    /// An organization may write one list for all of its computers, so such a folder is allowed, but the user should
    /// know that it does not count here. The settings dialog shows the warnings of every tool of a settings owner, so
    /// only one tool of the collection reports them, see FindFilesTool.GetSettingsWarnings.
    /// </remarks>
    internal static IReadOnlyList<string> GetWarnings(IReadOnlyDictionary<string, string> settingsValues)
    {
        var settings = Read(settingsValues);
        if (settings.FixedFolders.Count == 0)
            return [];

        var roots = FilesRoots.Resolve(settings, [], FolderList.HomeFolder);
        return
        [
            ..roots.MissingFixedFolders.Select(folder => string.Format(TB("The fixed folder '{0}' is not searched. {1}"), folder.Text, FolderList.DescribeIssue(folder, folderExists: false))),
            ..roots.ExcludedFixedFolders.Select(folder => string.Format(TB("The fixed folder '{0}' is not searched, because the excluded files and folders in these settings leave it out."), folder.Text))
        ];
    }

    /// <summary>
    /// Checks the values of the shared fields which an organization's configuration may have misspelled.
    /// </summary>
    /// <returns>Why the tools cannot run, or null when the shared fields are fine.</returns>
    internal static ToolConfigurationState? Validate(IReadOnlyDictionary<string, string> settingsValues)
    {
        //
        // The dropdown offers only valid values, but a value from an organization's configuration may be misspelled.
        // Guessing what it meant could search the home folder of a user whom the organization wanted to search only the
        // folders of the chat:
        //
        if (!ToolSettingsValueParser.TryValidateOptionValue(settingsValues, SEARCH_SCOPE_SETTING, ToolSettingsOptionSources.FILE_SEARCH_SCOPE, TA("The setting '{0}' holds the value '{1}', which is not one of the available options. Please choose one of the offered values."), out var searchScopeError))
            return new ToolConfigurationState { IsConfigured = false, Message = searchScopeError };

        // The same for the restriction: guessing a looser level could let the names of files out:
        if (!ToolSettingsValueParser.TryValidateOptionValue(settingsValues, OUTBOUND_DATA_RESTRICTION_SETTING, ToolSettingsOptionSources.OUTBOUND_DATA_RESTRICTION, TA("The setting '{0}' holds the value '{1}', which is not one of the available options. Please choose one of the offered values."), out var restrictionError))
            return new ToolConfigurationState { IsConfigured = false, Message = restrictionError };

        return null;
    }
}