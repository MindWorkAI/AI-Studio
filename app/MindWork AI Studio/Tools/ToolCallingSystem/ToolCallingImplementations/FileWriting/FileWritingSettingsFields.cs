using System.Globalization;

using AIStudio.Tools.FileWriting;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

using static AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting.FileWritingSettings;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The fields of the settings which every tool that writes files declares alike, together with their texts and checks.
/// </summary>
/// <remarks>
/// The list of excluded files and folders is that of the Files tools: whoever edits it here edits it there. The
/// folders those tools reach are not declared, since they decide what the AI reads, not where it writes. The other way
/// around, the folder for new files counts for reading as well, see FilesRoots.
/// </remarks>
internal static class FileWritingSettingsFields
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FileWritingSettingsFields).Namespace, nameof(FileWritingSettingsFields));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(FileWritingSettingsFields).Namespace, nameof(FileWritingSettingsFields));

    /// <summary>
    /// Adds the fields to the settings of a tool.
    /// </summary>
    /// <param name="builder">The settings of the tool, as far as they are built.</param>
    internal static ToolSettingsSchemaBuilder AddTo(ToolSettingsSchemaBuilder builder) => builder
        .OptionalFolder(WRITE_FOLDER_SETTING)
        .OptionalFileExclusions(FilesToolSettings.EXCLUSIONS_SETTING)
        .Optional(MAX_FILE_MEGABYTES_SETTING);

    /// <summary>
    /// The label of a field, or null for a field of the tool's own.
    /// </summary>
    internal static string? GetLabel(string fieldName) => fieldName switch
    {
        WRITE_FOLDER_SETTING => TB("Folder for New Files"),
        MAX_FILE_MEGABYTES_SETTING => TB("Maximum Size of a File in Megabytes"),
        _ => FilesToolSettingsFields.GetLabel(fieldName)
    };

    /// <summary>
    /// The description of a field, or null for a field of the tool's own.
    /// </summary>
    internal static string? GetDescription(string fieldName) => fieldName switch
    {
        WRITE_FOLDER_SETTING => OperatingSystem.IsLinux()
            ? $"{TA("(Optional) The folder into which the AI writes files in every chat, next to the folders you choose there. By default, this is the folder 'AI Studio' inside your documents folder. AI Studio creates it with the first file. As long as the AI may write there, it also finds and reads the files in this folder.")} {TA("When you use AI Studio as a Flatpak, it may write into another folder only after you chose it through the folder dialog.")}"
            : TA("(Optional) The folder into which the AI writes files in every chat, next to the folders you choose there. By default, this is the folder 'AI Studio' inside your documents folder. AI Studio creates it with the first file. As long as the AI may write there, it also finds and reads the files in this folder."),

        MAX_FILE_MEGABYTES_SETTING => string.Format(TB("(Optional) How large a file may become which the AI writes, from {0} to {1} megabytes."), 1.ToString("N0", I18N.I.Culture), HIGHEST_MAX_FILE_MEGABYTES.ToString("N0", I18N.I.Culture)),
        _ => FilesToolSettingsFields.GetDescription(fieldName)
    };

    /// <summary>
    /// The value which applies while a field is empty, or null for a field of the tool's own.
    /// </summary>
    /// <param name="fieldName">The name of the field.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    internal static string? GetDefaultValue(string fieldName, DefaultWriteFolder defaultWriteFolder) => fieldName switch
    {
        WRITE_FOLDER_SETTING => defaultWriteFolder.FullPath,
        MAX_FILE_MEGABYTES_SETTING => DEFAULT_MAX_FILE_MEGABYTES.ToString(CultureInfo.InvariantCulture),
        _ => FilesToolSettingsFields.GetDefaultValue(fieldName)
    };

    /// <summary>
    /// Says why the AI cannot write into the folder of the settings on this computer.
    /// </summary>
    /// <remarks>
    /// An organization may name one folder for all of its computers, so such a folder is allowed, but the user should
    /// know that the AI then writes only into the folders of a chat.
    /// </remarks>
    /// <param name="settingsValues">The values of the settings, by field name.</param>
    /// <param name="defaultWriteFolder">The write folder which counts while the settings name none.</param>
    internal static IReadOnlyList<string> GetWarnings(IReadOnlyDictionary<string, string> settingsValues, DefaultWriteFolder defaultWriteFolder)
    {
        var homeFolder = FolderList.HomeFolder;
        var folder = WriteFolder.Resolve(settingsValues.GetValueOrDefault(WRITE_FOLDER_SETTING), defaultWriteFolder.FullPath, homeFolder);
        var issue = FileWriteRoots.Resolve(homeFolder, [], [], folder, FilesToolSettings.ReadExclusions(settingsValues)).WriteFolderIssue;
        return issue switch
        {
            WriteFolderIssue.NOT_SET when defaultWriteFolder.LinuxPackageType is LinuxPackageType.FLATPAK => [TA("There is no folder for new files yet, because as a Flatpak, AI Studio may write only into folders you choose through the folder dialog. Choose one, so that the AI can write files in every chat.")],
            WriteFolderIssue.NOT_SET => [TA("There is no folder for new files yet, because your system names no documents folder. Choose one, so that the AI can write files in every chat.")],
            WriteFolderIssue.NOT_ON_THIS_COMPUTER => [string.Format(TB("The folder for new files '{0}' is out of reach for the AI. {1}"), folder!.Text, FolderList.DescribeIssue(folder, folderExists: false))],
            WriteFolderIssue.MISSING => [string.Format(TB("The folder for new files '{0}' cannot be created right now, because the folder it lies in does not exist."), folder!.Text)],
            WriteFolderIssue.EXCLUDED => [string.Format(TB("The folder for new files '{0}' is out of reach for the AI, because the excluded files and folders in these settings leave it out."), folder!.Text)],
            _ => [],
        };
    }

    /// <summary>
    /// Checks the values which an organization's configuration may have misspelled.
    /// </summary>
    /// <returns>Why the tools cannot run, or null when the fields are fine.</returns>
    internal static ToolConfigurationState? Validate(IReadOnlyDictionary<string, string> settingsValues) =>
        ToolSettingsValueParser.TryReadBoundedOptionalPositiveInt(settingsValues, MAX_FILE_MEGABYTES_SETTING, HIGHEST_MAX_FILE_MEGABYTES, TB("The setting '{0}' must be a positive integer."), TB("The setting '{0}' must be less than or equal to {1}."), out _, out var error)
            ? null
            : new ToolConfigurationState { IsConfigured = false, Message = error };
}