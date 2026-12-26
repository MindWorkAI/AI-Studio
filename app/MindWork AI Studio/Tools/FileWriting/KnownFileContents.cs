using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// What the AI knows of the files it works with while it writes one answer.
/// </summary>
/// <remarks>
/// Counts for one answer only: neither the result of a tool nor the content which the AI wrote into a file goes along with
/// a later message, see ToolInvocationTrace.Result and IToolImplementation.ContentTraceArgumentNames. In the next answer,
/// the AI therefore no longer knows the content of a file, whoever wrote it.<br/><br/>
///
/// A model may ask for several calls at once. It wrote all their arguments before it saw a single result, so what a call
/// of the round lets it know counts only once the round is over, see EndRound.
/// </remarks>
public sealed class KnownFileContents
{
    private readonly List<KnownFileContent> contents = [];

    private readonly List<KnownFileContent> contentsOfThisRound = [];

    /// <summary>
    /// Keeps what a call lets the AI know. It counts from the next round on.
    /// </summary>
    /// <param name="newContents">What the call lets the AI know, see ToolExecutionResult.KnownFileContents.</param>
    public void Add(IEnumerable<KnownFileContent> newContents) => this.contentsOfThisRound.AddRange(newContents);

    /// <summary>
    /// Says that the calls of a round are over, and that the AI is about to read their results.
    /// </summary>
    public void EndRound()
    {
        this.contents.AddRange(this.contentsOfThisRound);
        this.contentsOfThisRound.Clear();
    }

    /// <summary>
    /// Finds the parts of a file which the AI knew when it wrote the calls of this round.
    /// </summary>
    /// <param name="file">The file as it is now.</param>
    /// <returns>The parts, none when the AI does not know the file as it is now.</returns>
    public IReadOnlyList<KnownFilePart> FindParts(FileState file) => FindParts(this.contents, file);

    /// <summary>
    /// Finds the parts of a file which the AI will know once this round is over.
    /// </summary>
    /// <remarks>
    /// For a call which adds to a file: whoever knows all of the file before knows all of it afterward as well.
    /// </remarks>
    /// <param name="file">The file as it is now.</param>
    /// <returns>The parts, none when the AI will not know the file as it is now.</returns>
    public IReadOnlyList<KnownFilePart> FindPartsAfterThisRound(FileState file) => FindParts(this.contents.Concat(this.contentsOfThisRound), file);

    /// <summary>
    /// Finds out how much of a file some parts cover.
    /// </summary>
    /// <remarks>
    /// Follows the parts from the beginning of the file on, in whatever order they were read. The model may begin a part
    /// anywhere up to the place where the last one ended; only a part which begins within a unit has to begin right there,
    /// since the characters skipped may reach over several units.
    /// </remarks>
    /// <param name="parts">The parts of the file which the AI knows.</param>
    public static FileContentKnowledge KnowledgeOf(IReadOnlyList<KnownFilePart> parts)
    {
        if (parts.Count is 0)
            return FileContentKnowledge.NONE;

        List<KnownFilePart> remainingParts = [..parts];
        var end = FilePosition.START;
        while (remainingParts.FindIndex(part => part.From == end || (part.From.SkippedCharacters is 0 && part.From.CompareTo(end) <= 0)) is >= 0 and var index)
        {
            if (remainingParts[index].Next is not { } next)
                return FileContentKnowledge.WHOLE;

            if (next.CompareTo(end) > 0)
                end = next;

            remainingParts.RemoveAt(index);
        }

        return FileContentKnowledge.PART;
    }

    private static IReadOnlyList<KnownFilePart> FindParts(IEnumerable<KnownFileContent> contents, FileState file) => [..contents.Where(content => content.File.IsUnchangedFrom(file)).SelectMany(content => content.Parts)];
}