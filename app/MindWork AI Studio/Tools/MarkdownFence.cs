namespace AIStudio.Tools;

/// <summary>
/// Finds the fence for code which holds texts nobody checked.
/// </summary>
public static class MarkdownFence
{
    private const int LEAST_LENGTH = 3;

    /// <summary>
    /// The fence for a block: longer than every run of backticks in its texts, so that none of them closes the block.
    /// </summary>
    /// <param name="contents">The texts of the block.</param>
    /// <returns>The fence, which opens and closes the block.</returns>
    public static string Around(IEnumerable<string> contents) => new('`', Math.Max(LEAST_LENGTH, contents.Select(LongestBacktickRun).DefaultIfEmpty(0).Max() + 1));

    /// <summary>
    /// The fence for code within a line, which may be shorter than the one for a block.
    /// </summary>
    /// <param name="content">The code.</param>
    /// <returns>The fence, which opens and closes the code.</returns>
    public static string AroundInline(string content) => new('`', LongestBacktickRun(content) + 1);

    private static int LongestBacktickRun(string text)
    {
        var longest = 0;
        var run = 0;
        foreach (var character in text)
        {
            run = character == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        return longest;
    }
}