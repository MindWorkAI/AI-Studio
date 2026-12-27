namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// What a model has to know about every tool which writes files, in one place for all of them.
/// </summary>
/// <remarks>
/// Create Table is an entry of its own in the tool selection, next to the collection of the other tools which write
/// files, and the user may select either of them or both. The rules are the same for all of these tools, so a request
/// holds them once: in the section of the collection, or, when the request offers none of its tools, in the section of
/// Create Table.
/// </remarks>
internal static class FileWritingInstructions
{
    /// <summary>
    /// The rules for every tool which writes files.
    /// </summary>
    internal const string SHARED_RULES = """
                                         The tools for creating files write into the folders on the computer of the user which are listed in the description of each tool.
                                         - Create a file only when the user asks for one, or for something to be saved or exported. Otherwise, answer in the chat.
                                         - A path starts with the label of its folder, followed by the path inside that folder and the name of the file. Choose the folder which fits the request, and a short, telling name in the language of the user.
                                         - By default, no tool touches an existing file. When the file exists and the user did not say what to do with it, choose another name. Set `if_exists` to `overwrite` only when the user wants the existing file replaced or changed.
                                         - Replacing a file discards all of its content, also what the user changed in it meanwhile. You do not remember the content of a file from an earlier answer, not even of one you wrote. So before you replace a file, read all of it as it is now, in the same answer, and write it only after you got the content. Carry over everything the user did not ask you to change. Otherwise, the call returns the error `NOT_READ`, and the file stays as it is.
                                         - When no tool of this chat reads files, save a new file next to the existing one instead of replacing it, and say so. Tell the user that you can change the existing file itself once they select a tool for reading files in the tool selection of the chat, which may offer one.
                                         - The user confirms every call before it runs. When the user declines one, no file was written.
                                         - The user sees every written file below your answer and can open it there. So name the file, say in a sentence what it holds, and do not repeat its content.
                                         - Hidden files and folders, such as those whose names begin with a dot, and the files and folders the user excluded stay out of reach.
                                         - An error names a `code` and says what is the case, e.g., `EXISTS` when a file of this name exists already. Never claim that a file was written when its call returned an error.
                                         """;

    /// <summary>
    /// Whether the model surely gets a tool of the collection, whose section then holds the shared rules.
    /// </summary>
    /// <remarks>
    /// Without the candidates, nobody knows, and rules which stand there twice are better than none. The same holds when
    /// the model searches its tools: it may load Create Table alone.
    /// </remarks>
    /// <param name="context">The request.</param>
    internal static bool ComeWithTheCollection(ToolResolutionContext context) => !context.SearchesTools && context.CandidateToolIds is { } candidateToolIds && FileWritingToolCollection.TOOL_IDS.Any(candidateToolIds.Contains);
}