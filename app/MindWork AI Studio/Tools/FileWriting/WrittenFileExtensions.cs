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
}