using AIStudio.Tools.FileSearch;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// The folders a tool may write into, and those whose labels it understands.
/// </summary>
/// <param name="KnownRoots">Every folder whose label a path may begin with: those the Files tools reach, under the same labels, and the write folder.</param>
/// <param name="WritableRoots">Those of them which may be written into, together with their subfolders: the folders of the chat, then the write folder.</param>
/// <param name="WriteFolder">The write folder of the settings among the writable ones; null when there is none.</param>
/// <param name="WriteFolderIssue">Why the write folder is not among them; NONE when it is.</param>
internal sealed record FileWriteRootSet(IReadOnlyList<FileSearchRoot> KnownRoots, IReadOnlyList<FileSearchRoot> WritableRoots, FileSearchRoot? WriteFolder, WriteFolderIssue WriteFolderIssue);