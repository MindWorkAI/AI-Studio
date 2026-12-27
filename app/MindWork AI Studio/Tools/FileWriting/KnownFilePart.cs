using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// A part of a file which the AI knows, because it read or wrote it.
/// </summary>
/// <param name="From">Where the part begins.</param>
/// <param name="Next">Where the file goes on behind the part, or null when the file ends with it.</param>
public sealed record KnownFilePart(FilePosition From, FilePosition? Next)
{
    /// <summary>
    /// The whole file.
    /// </summary>
    public static readonly KnownFilePart WHOLE_FILE = new(FilePosition.START, null);
}