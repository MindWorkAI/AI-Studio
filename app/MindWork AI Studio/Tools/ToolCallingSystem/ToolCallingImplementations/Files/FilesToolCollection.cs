using AIStudio.Provider;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Files;

/// <summary>
/// The tools which work with the files on the computer of the user, such as Find Files.
/// </summary>
/// <remarks>
/// Every tool of the collection reaches the same folders, see FilesRoots, and shares the settings which decide them, see
/// FilesToolSettingsFields. So the user and the organization trust and switch them as one: reading a file which a
/// search found, with less trust than the search itself asks for, would protect nothing.
/// </remarks>
public sealed class FilesToolCollection : IToolCollection
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FilesToolCollection).Namespace, nameof(FilesToolCollection));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(FilesToolCollection).Namespace, nameof(FilesToolCollection));

    public ToolCollectionDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.FILES_COLLECTION_ID,
        ToolIds = [ToolSelectionRules.FIND_FILES_TOOL_ID],

        //
        // The names of files and folders say a lot about the user, e.g., about customers, projects, or health, and no
        // folder carries a level of its own, as a data source or a mailbox does. Hence the level which the default
        // scheme gives every cloud provider: a scheme which trusts a provider less keeps the files from it.
        //
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        DescriptionForLLM = "Find files on the computer of the user by their names. The user confirms every call."
    };

    public string Icon => AppIcons.FIND_FILES;

    public string GetDisplayName() => TB("Files");

    public string GetDescription() => TA("Lets the AI find files on your computer by their names. You confirm every call.");
}