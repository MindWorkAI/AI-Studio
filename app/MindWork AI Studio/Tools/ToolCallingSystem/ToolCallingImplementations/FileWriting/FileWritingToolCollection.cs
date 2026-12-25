using AIStudio.Provider;
using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// The tools which write files on the computer of the user: Write File, Create Document, and Create Table.
/// </summary>
/// <remarks>
/// A collection of its own next to that of the Files tools: selections, locks, the minimum provider confidence, and the
/// consent before work in the background count per collection, and letting an AI read files does not mean letting it
/// write them. Both share their settings, see FileWritingSettings.
/// </remarks>
public sealed class FileWritingToolCollection : IToolCollection
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(FileWritingToolCollection).Namespace, nameof(FileWritingToolCollection));

    private static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(FileWritingToolCollection).Namespace, nameof(FileWritingToolCollection));

    public ToolCollectionDefinition GetDefinition() => new()
    {
        Id = ToolSelectionRules.CREATE_FILES_COLLECTION_ID,
        ToolIds = [ToolSelectionRules.WRITE_FILE_TOOL_ID, ToolSelectionRules.CREATE_DOCUMENT_TOOL_ID, ToolSelectionRules.CREATE_TABLE_TOOL_ID],

        // The model learns the labels of the folders, which are as sensitive as the names of files, see FilesToolCollection:
        MinimumProviderConfidence = ConfidenceLevel.MEDIUM,
        DescriptionForLLM = "Create files on the computer of the user, and save or export results into them. The user confirms every call.",
        SystemPromptInstructions = """
                                   The tools for creating files write into the folders on the computer of the user which are listed in the description of each tool.
                                   - Create a file only when the user asks for one, or for something to be saved or exported. Otherwise, answer in the chat.
                                   - A path starts with the label of its folder, followed by the path inside that folder and the name of the file. Choose the folder which fits the request, and a short, telling name in the language of the user.
                                   - By default, no tool touches an existing file. When the file exists and the user did not say what to do with it, choose another name. Set `if_exists` to `overwrite` only when the user wants the existing file replaced.
                                   - The user confirms every call before it runs. When the user declines one, no file was written.
                                   - The user sees every written file below your answer and can open it there. So name the file, say in a sentence what it holds, and do not repeat its content.
                                   - Hidden files and folders, such as those whose names begin with a dot, and the files and folders the user excluded stay out of reach.
                                   - An error names a `code` and says what is the case, e.g., `EXISTS` when a file of this name exists already. Never claim that a file was written when its call returned an error.
                                   """
    };

    public string Icon => AppIcons.CREATE_FILES;

    public string GetDisplayName() => TB("Create & Export Files");

    public string GetDescription() => TA("Lets the AI save its results as files on your computer, in the folders you choose for a chat or in the folder for new files. You confirm every new file and, each time, every change to an existing one.");
}