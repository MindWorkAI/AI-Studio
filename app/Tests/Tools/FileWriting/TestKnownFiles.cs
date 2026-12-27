using AIStudio.Tools.FileWriting;

namespace AIStudio.Tests.Tools.FileWriting;

/// <summary>
/// Lets the AI know files in tests which need no tool to read them.
/// </summary>
internal static class TestKnownFiles
{
    /// <param name="contents">What the AI knows of the files in its answer.</param>
    extension(KnownFileContents contents)
    {
        /// <summary>
        /// Lets the AI know a file as it is now, as if it had read it in the round before.
        /// </summary>
        /// <param name="path">The full path of the file.</param>
        /// <param name="part">What it read; when left out, all of the file.</param>
        public void AddReadFile(string path, KnownFilePart? part = null) => contents.AddFinishedCall([new(FileState.Read(path)!, [part ?? KnownFilePart.WHOLE_FILE])]);

        /// <summary>
        /// Keeps what a call lets the AI know and ends its round, as the loop does.
        /// </summary>
        /// <param name="newContents">What the call lets the AI know.</param>
        public void AddFinishedCall(IEnumerable<KnownFileContent> newContents)
        {
            contents.Add(newContents);
            contents.EndRound();
        }
    }
}