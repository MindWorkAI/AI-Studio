using AIStudio.Tools.FileWriting;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// A file which a call wrote, see FileWriter.WriteAsync.
/// </summary>
/// <param name="Plan">What the call did.</param>
/// <param name="File">The file, as the call left it.</param>
/// <param name="KnownContents">What the call lets the AI know of the file, see ToolExecutionResult.KnownFileContents.</param>
internal sealed record FileWriteOutcome(FileWritePlan Plan, WrittenFile File, IReadOnlyList<KnownFileContent> KnownContents);