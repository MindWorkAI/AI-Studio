using AIStudio.Chat;
using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Finds the files which tool calls wrote.
/// </summary>
public static class WrittenFileExtensions
{
    /// <param name="invocations">The tool calls of an answer.</param>
    extension(IEnumerable<ToolInvocationTrace> invocations)
    {
        /// <summary>
        /// The files the calls wrote, each of them once, as the last call left it.
        /// </summary>
        /// <returns>The files in the order in which the calls first wrote them.</returns>
        public IReadOnlyList<WrittenFile> CollectWrittenFiles()
        {
            var files = new List<WrittenFile>();
            foreach (var file in invocations.OrderBy(invocation => invocation.Order).SelectMany(invocation => invocation.WrittenFiles))
            {
                var index = files.FindIndex(known => PathTools.COMPARER.Equals(known.Path, file.Path));
                if (index < 0)
                    files.Add(file);
                else
                    files[index] = file;
            }

            return files;
        }
    }

    /// <param name="chatThread">The chat.</param>
    extension(ChatThread chatThread)
    {
        /// <summary>
        /// Whether everything in a file came from the AI in this chat, and nobody changed the file since.
        /// </summary>
        /// <remarks>
        /// Adding to such a file touches nothing of the user, so it needs no confirmation of its own. The size and the
        /// time of the last change say whether the file still is as the last call left it.
        /// </remarks>
        /// <param name="target">The file.</param>
        /// <param name="file">What the file system says about it.</param>
        internal bool WroteAlone(FileWriteTarget target, FileInfo file)
        {
            var lastWritten = chatThread.Blocks
                .Select(block => block.Content)
                .OfType<ContentText>()
                .SelectMany(content => content.ToolInvocations.OrderBy(invocation => invocation.Order))
                .SelectMany(invocation => invocation.WrittenFiles)
                .LastOrDefault(written => PathTools.COMPARER.Equals(written.Path, target.FullPath));

            return lastWritten is { IsByAIAlone: true } && lastWritten.SizeBytes == file.Length && lastWritten.LastWriteUtc.UtcDateTime == file.LastWriteTimeUtc;
        }
    }
}