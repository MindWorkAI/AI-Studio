using AIStudio.Provider;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The tools which write texts and documents on the computer of the user: Write File and Create Document.
/// </summary>
/// <remarks>
/// A collection of its own next to that of the Files tools: selections, locks, the minimum provider confidence, and the
/// consent before work in the background count per collection, and letting an AI read files does not mean letting it
/// write them. Both share their settings, see FileWritingSettings.<br/><br/>
///
/// Create Table stays outside, since it brings the Mathematics tools along, see ToolSelectionRules.COMPANION_TOOL_IDS:
/// whoever only wants a letter written would otherwise get tools for computing with it.
/// </remarks>
public sealed class FileWritingToolCollection : IToolCollection
{
    /// <summary>
    /// The tools of the collection, in the order in which they are listed.
    /// </summary>
    internal static readonly IReadOnlyList<string> TOOL_IDS = [ToolSelectionRules.WRITE_FILE_TOOL_ID, ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID];

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FileWritingToolCollection).Namespace, nameof(FileWritingToolCollection));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(FileWritingToolCollection).Namespace, nameof(FileWritingToolCollection));

    public ToolCollectionDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.CREATE_FILES_COLLECTION_ID,
        ToolIds = TOOL_IDS,

        // The model learns the labels of the folders, which are as sensitive as the names of files, see FilesToolCollection:
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        DescriptionForLLM = "Create files on the computer of the user, and save or export results into them. The user confirms every call.",
        SystemPromptInstructions = FileWritingInstructions.SHARED_RULES,
    };

    public string Icon => AppIcons.CREATE_FILES;

    public string GetDisplayName() => TB("Create & Export Files");

    public string GetDescription() => TA("Lets the AI save its results as files on your computer, in the folders you choose for a chat or in the folder for new files. You confirm every new file and, each time, every change to an existing one.");
}