using System.Security.Cryptography;

namespace Build.Tools;

/// <summary>
/// Computes hashes of files, as GitHub and GitLab announce them for their downloads.
/// </summary>
public static class FileHashes
{
    /// <summary>
    /// Computes the SHA-256 hash of a file, which it reads as a stream.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The hash in lowercase hexadecimal digits.</returns>
    public static async Task<string> ComputeSha256Async(string path)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream));
    }
}