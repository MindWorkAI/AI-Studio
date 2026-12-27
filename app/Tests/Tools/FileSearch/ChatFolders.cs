using AIStudio.Tools.FileSearch;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Creates the folders of a chat for the tests of the tools which work with files.
/// </summary>
internal static class ChatFolders
{
    /// <param name="path">The full path of the folder, in which the AI may only read.</param>
    public static ChatFolder Read(string path) => new() { Path = path, Access = ChatFolderAccess.READ };

    /// <param name="path">The full path of the folder, in which the AI may read and write.</param>
    public static ChatFolder ReadAndWrite(string path) => new() { Path = path, Access = ChatFolderAccess.READ_AND_WRITE };
}