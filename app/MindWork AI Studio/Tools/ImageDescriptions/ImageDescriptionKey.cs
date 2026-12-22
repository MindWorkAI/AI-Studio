using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using AIStudio.AIOperations.ImageDescription;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Names the stored description which answers a request about an image.
/// </summary>
/// <remarks>
/// The key stands for everything the answer depends on: the content of the image, the question, the model with the
/// place where it runs, and the instructions AI Studio gives it. Should any of it change, AI Studio finds no stored
/// description and asks again. The path of the image is no part of it, so a description also counts for a copy of the
/// image, for a moved one, and on the next computer.<br/><br/>
///
/// A host which picks its model itself, e.g., llama.cpp, tells no ID. A description stays there when the host changes
/// the model.
/// </remarks>
internal static class ImageDescriptionKey
{
    /// <summary>
    /// Creates the key of a request.
    /// </summary>
    /// <param name="contentHash">The SHA-256 of the image file, see FileContentHash.</param>
    /// <param name="question">The question about the image; empty for none.</param>
    /// <param name="provider">The provider whose model describes the image.</param>
    /// <returns>The key, a SHA-256 in lowercase hexadecimal digits.</returns>
    public static string Of(string contentHash, string question, AIStudio.Settings.Provider provider)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(hash, contentHash);
        Append(hash, question.Trim());
        Append(hash, provider.UsedLLMProvider.ToString());
        Append(hash, provider.Host.ToString());
        Append(hash, provider.Hostname);
        Append(hash, provider.Model.Id);
        Append(hash, ImageDescriptionOperation.JOB_DESCRIPTION);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    /// Adds a part along with its length, so that no two requests make up the same text when their parts are joined.
    /// </summary>
    private static void Append(IncrementalHash hash, string part)
    {
        var bytes = Encoding.UTF8.GetBytes(part);
        Span<byte> length = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
        hash.AppendData(length);
        hash.AppendData(bytes);
    }
}