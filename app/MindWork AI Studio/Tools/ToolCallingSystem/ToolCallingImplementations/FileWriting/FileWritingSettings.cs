using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The settings of the tools which write files.
/// </summary>
/// <remarks>
/// They share the settings owner of the Files tools: a file which one tool writes is a file another one may read again,
/// under the same path. So a tool which writes knows every folder the Files tools reach, although it declares only the
/// settings it adds, see FileWritingSettingsFields.
/// </remarks>
/// <param name="Files">The settings of the Files tools, for the folders they reach and the files no tool touches.</param>
/// <param name="WriteFolderEntry">The entry of the folder into which the tools write in every chat, with its placeholders; empty for the default, see WriteFolder.Resolve.</param>
/// <param name="MaxFileMegabytes">How large a file may become.</param>
internal sealed record FileWritingSettings(FilesToolSettings Files, string WriteFolderEntry, int MaxFileMegabytes)
{
    internal const string WRITE_FOLDER_SETTING = "writeFolder";
    internal const string MAX_FILE_MEGABYTES_SETTING = "maxFileMegabytes";

    // Far more than a model writes at once, so only adding to a file again and again gets there:
    internal const int DEFAULT_MAX_FILE_MEGABYTES = 50;

    internal const int HIGHEST_MAX_FILE_MEGABYTES = 1_000;

    //
    // Tools which read the settings of an owner get only the fields they declare. These stand for all fields of the
    // owner which count for writing:
    //
    private static readonly ToolDefinition[] FIELDS =
    [
        new() { Id = FilesToolSettingsFields.OWNER_ID, SettingsSchema = FilesToolSettingsFields.AddTo(ToolSettingsSchemaBuilder.Create()).Build() },
        new() { Id = FilesToolSettingsFields.OWNER_ID, SettingsSchema = FileWritingSettingsFields.AddTo(ToolSettingsSchemaBuilder.Create()).Build() },
    ];

    /// <summary>
    /// How large a file may become, in bytes.
    /// </summary>
    public long MaxFileBytes => FolderFileSelection.MegabytesToBytes(this.MaxFileMegabytes);

    /// <summary>
    /// Loads the settings, as the user and the organization set them right now.
    /// </summary>
    /// <param name="toolSettingsService">The service which keeps the settings of the tools.</param>
    internal static async Task<FileWritingSettings> LoadAsync(ToolSettingsService toolSettingsService) => Read(await toolSettingsService.GetSettingsAsync(FIELDS));

    /// <summary>
    /// Reads the settings.
    /// </summary>
    /// <remarks>
    /// A size out of range never gets here: it keeps the tools from running, see FileWritingSettingsFields.Validate.
    /// </remarks>
    /// <param name="settingsValues">The values of the settings, by field name.</param>
    internal static FileWritingSettings Read(IReadOnlyDictionary<string, string> settingsValues) => new(
        FilesToolSettings.Read(settingsValues),
        settingsValues.GetValueOrDefault(WRITE_FOLDER_SETTING) ?? string.Empty,
        Math.Clamp(ToolSettingsValueParser.ReadOptionalPositiveInt(settingsValues, MAX_FILE_MEGABYTES_SETTING) ?? DEFAULT_MAX_FILE_MEGABYTES, 1, HIGHEST_MAX_FILE_MEGABYTES));
}