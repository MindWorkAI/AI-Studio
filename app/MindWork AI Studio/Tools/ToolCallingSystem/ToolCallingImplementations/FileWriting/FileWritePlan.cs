using AIStudio.Tools.FileWriting;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// What a call which writes a file is about to do, as things stand right now, see FileWritingAccess.Plan.
/// </summary>
/// <remarks>
/// The confirmation describes the plan, and the call makes it anew before it writes: the file may have come into being or
/// changed meanwhile.
/// </remarks>
/// <param name="Target">The file.</param>
/// <param name="Action">What happens to it.</param>
/// <param name="PreviousBytes">How large it is now; 0 when it does not exist.</param>
/// <param name="WasByAIAlone">Whether everything in the file so far came from the AI in this chat; true when it does not exist.</param>
/// <param name="IsByAIAlone">Whether everything in the file will come from the AI in this chat, see WrittenFile.IsByAIAlone.</param>
/// <param name="Requirement">How firmly the call has to be confirmed.</param>
internal sealed record FileWritePlan(FileWriteTarget Target, FileWriteAction Action, long PreviousBytes, bool WasByAIAlone, bool IsByAIAlone, ToolApprovalRequirement Requirement)
{
    /// <summary>
    /// The parts of the file, as it is now, which the AI knows, see KnownFileContents; none when it does not exist.
    /// </summary>
    /// <remarks>
    /// For a call which adds to the file, they include what other calls of the same round let the AI know.
    /// </remarks>
    public IReadOnlyList<KnownFilePart> KnownParts { get; init; } = [];
}