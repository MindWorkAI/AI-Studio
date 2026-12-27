using System.Buffers;
using System.Text;

using AIStudio.Tools.FileWriting;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Reads the text of a file to which a call adds something, piece by piece and never as a whole.
/// </summary>
/// <remarks>
/// The file has to be a text in UTF-8: a text in another encoding would become unreadable from where the new one begins,
/// and anything else would break.
/// </remarks>
internal static class ExistingText
{
    private const int BUFFER_SIZE = 64 * 1024;

    /// <summary>
    /// Copies the text of a file. Its bytes stay as they are.
    /// </summary>
    /// <param name="plan">The file.</param>
    /// <param name="isTable">Whether it is a CSV or TSV file; only such a text is followed to its end.</param>
    /// <param name="stream">Where the copy goes.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <returns>How the text ends.</returns>
    /// <exception cref="ToolExecutionBlockedException">The file holds no such text, or changed meanwhile.</exception>
    public static async Task<CsvTextEnd> CopyAsync(FileWritePlan plan, bool isTable, Stream stream, CancellationToken token)
    {
        var end = new CsvTextEnd();
        var decoder = ByteOrderMark.STRICT_UTF8_WITHOUT_MARK.GetDecoder();
        var bytes = ArrayPool<byte>.Shared.Rent(BUFFER_SIZE);
        var characters = ArrayPool<char>.Shared.Rent(Encoding.UTF8.GetMaxCharCount(BUFFER_SIZE));
        try
        {
            await using var existingFile = Open(plan.Target);
            var copiedBytes = 0L;
            int count;
            do
            {
                count = await existingFile.ReadAsync(bytes.AsMemory(0, BUFFER_SIZE), token);
                var characterCount = decoder.GetChars(bytes.AsSpan(0, count), characters, flush: count == 0);
                var text = characters.AsSpan(0, characterCount);
                if (text.Contains('\0'))
                    throw FileWritingRefusals.NotText(plan.Target);

                if (isTable)
                    end.Read(text);

                await stream.WriteAsync(bytes.AsMemory(0, count), token);
                copiedBytes += count;
            }
            while (count > 0);

            return copiedBytes == plan.PreviousBytes ? end : throw FileWritingRefusals.NotConfirmed(plan.Target);
        }
        catch (DecoderFallbackException)
        {
            throw FileWritingRefusals.NotText(plan.Target);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
            ArrayPool<char>.Shared.Return(characters);
        }
    }

    /// <summary>
    /// Reads the beginning of a file.
    /// </summary>
    /// <param name="target">The file.</param>
    /// <param name="maxCharacters">How many characters to read at most.</param>
    /// <param name="token">The cancellation token of the call.</param>
    /// <returns>The text, without a byte order mark. It ends before this many characters only where the file does.</returns>
    /// <exception cref="ToolExecutionBlockedException">The file holds no such text.</exception>
    public static async Task<string> ReadBeginningAsync(FileWriteTarget target, int maxCharacters, CancellationToken token)
    {
        var characters = ArrayPool<char>.Shared.Rent(maxCharacters + 1);
        try
        {
            using var reader = new StreamReader(Open(target), ByteOrderMark.STRICT_UTF8_WITHOUT_MARK, detectEncodingFromByteOrderMarks: false, BUFFER_SIZE);

            // One more, since the mark is a character of its own:
            var count = await reader.ReadBlockAsync(characters.AsMemory(0, maxCharacters + 1), token);
            var text = characters.AsSpan(0, count);
            if (text.Contains('\0'))
                throw FileWritingRefusals.NotText(target);

            text = text is ['\uFEFF', ..] ? text[1..] : text;
            return new string(text[..Math.Min(text.Length, maxCharacters)]);
        }
        catch (DecoderFallbackException)
        {
            throw FileWritingRefusals.NotText(target);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(characters);
        }
    }

    private static FileStream Open(FileWriteTarget target) => new(target.PhysicalPath, FileMode.Open, FileAccess.Read, FileShare.Read, BUFFER_SIZE, FileOptions.Asynchronous | FileOptions.SequentialScan);
}