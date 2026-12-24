using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace SharedTools;

/// <summary>
/// Computes the hash of a tool plugin from its files, one after the other.
/// </summary>
/// <remarks>
/// For each file, in ordinal order of the paths, the hash takes the number of bytes of the path as a
/// 32-bit integer, the path in UTF-8, the number of bytes of the content as a 64-bit integer, and the
/// content; both integers in little-endian. The hash is the SHA-256 of all of this, as hexadecimal
/// digits in uppercase.<br/><br/>
/// Organizations approve a tool plugin by this hash, so whoever changes the format withdraws every
/// approval. The lengths keep two different sets of files apart which would otherwise give the same
/// bytes, such as a file "ab" with the content "c" and a file "a" with the content "bc".
/// </remarks>
public sealed class ToolPluginHashWriter : IDisposable
{
    private const int BUFFER_SIZE = 81_920;

    /// <summary>
    /// Writes the paths in UTF-8 and refuses a path which UTF-8 cannot hold, instead of replacing a character.
    /// </summary>
    private static readonly UTF8Encoding PATH_ENCODING = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly IncrementalHash pluginHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly SortedDictionary<string, string> fileHashes = new(StringComparer.Ordinal);
    private string? previousPath;

    /// <summary>
    /// Adds a file whose content is in memory.
    /// </summary>
    /// <param name="relativePath">The path relative to the plugin directory, see ToolPluginFile.</param>
    /// <param name="content">The content.</param>
    public void Add(string relativePath, ReadOnlySpan<byte> content)
    {
        this.AppendHeader(relativePath, content.Length);
        this.pluginHash.AppendData(content);
        this.fileHashes[relativePath] = Convert.ToHexString(SHA256.HashData(content));
    }

    /// <summary>
    /// Adds a file by reading its content to the end, without keeping it in memory.
    /// </summary>
    /// <param name="relativePath">The path relative to the plugin directory, see ToolPluginFile.</param>
    /// <param name="content">The content.</param>
    /// <param name="length">The length of the file when it was listed.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <remarks>Throws a ToolPluginFileException when the content is longer or shorter than the given length.</remarks>
    public async Task AddAsync(string relativePath, Stream content, long length, CancellationToken cancellationToken = default)
    {
        this.AppendHeader(relativePath, length);

        using var fileHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(BUFFER_SIZE);
        try
        {
            long readBytes = 0;
            int count;
            while ((count = await content.ReadAsync(buffer.AsMemory(0, BUFFER_SIZE), cancellationToken)) > 0)
            {
                readBytes += count;
                if (readBytes > length)
                    throw new ToolPluginFileException(ToolPluginFileProblem.CHANGED_WHILE_READING, relativePath);

                this.pluginHash.AppendData(buffer, 0, count);
                fileHash.AppendData(buffer, 0, count);
            }

            if (readBytes != length)
                throw new ToolPluginFileException(ToolPluginFileProblem.CHANGED_WHILE_READING, relativePath);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        this.fileHashes[relativePath] = Convert.ToHexString(fileHash.GetHashAndReset());
    }

    /// <summary>
    /// Ends the hash, after the last file.
    /// </summary>
    /// <returns>The hash over all files and the hash of each file.</returns>
    public ToolPluginHashResult Finish() => new(Convert.ToHexString(this.pluginHash.GetHashAndReset()), new SortedDictionary<string, string>(this.fileHashes, StringComparer.Ordinal));

    private void AppendHeader(string relativePath, long length)
    {
        // Only one order gives the same hash everywhere:
        if (this.previousPath is not null && string.CompareOrdinal(this.previousPath, relativePath) >= 0)
            throw new InvalidOperationException($"The files of a tool plugin have to be added in the ordinal order of their paths, but '{relativePath}' came after '{this.previousPath}'.");

        this.previousPath = relativePath;
        var path = PATH_ENCODING.GetBytes(relativePath);
        Span<byte> number = stackalloc byte[sizeof(long)];

        BinaryPrimitives.WriteInt32LittleEndian(number, path.Length);
        this.pluginHash.AppendData(number[..sizeof(int)]);
        this.pluginHash.AppendData(path);

        BinaryPrimitives.WriteInt64LittleEndian(number, length);
        this.pluginHash.AppendData(number);
    }

    #region Implementation of IDisposable

    public void Dispose() => this.pluginHash.Dispose();

    #endregion
}