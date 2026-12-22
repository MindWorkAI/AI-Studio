using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using AIStudio.AIOperations.ImageDescription;
using AIStudio.AIOperations.ImageQuestion;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Names the stored description of an image, and the stored answer to a question about it.
/// </summary>
/// <remarks>
/// A key stands for everything the text depends on: the content of the image, the model with the place where it runs, the
/// instructions AI Studio gives it, and the question for an answer. Should any of it change, AI Studio finds nothing
/// stored and asks again. The path of the image is no part of it, so a description also counts for a copy of the image,
/// for a moved one, and on the next computer.<br/><br/>
///
/// A host which picks its model itself, e.g., llama.cpp, tells no ID. A description stays there when the host changes
/// the model.
/// </remarks>
internal static class ImageDescriptionKey
{
    /// <summary>
    /// Creates the key of the description of an image.
    /// </summary>
    /// <param name="contentHash">The SHA-256 of the image file, see FileContentHash.</param>
    /// <param name="provider">The provider whose model describes the image.</param>
    /// <returns>The key, a SHA-256 in lowercase hexadecimal digits.</returns>
    public static string OfDescription(string contentHash, AIStudio.Settings.Provider provider) => Of(contentHash, provider, ImageDescriptionOperation.JOB_DESCRIPTION);

    /// <summary>
    /// Creates the key of the answer to a question about an image.
    /// </summary>
    /// <param name="contentHash">The SHA-256 of the image file, see FileContentHash.</param>
    /// <param name="question">The question about the image.</param>
    /// <param name="provider">The provider whose model answers the question.</param>
    /// <returns>The key, a SHA-256 in lowercase hexadecimal digits.</returns>
    public static string OfAnswer(string contentHash, string question, AIStudio.Settings.Provider provider) => Of(contentHash, provider, ImageQuestionOperation.JOB_DESCRIPTION, question.Trim());

    private static string Of(string contentHash, AIStudio.Settings.Provider provider, params ReadOnlySpan<string> instructions)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(hash, contentHash);
        Append(hash, provider.UsedLLMProvider.ToString());
        Append(hash, provider.Host.ToString());
        Append(hash, provider.Hostname);
        Append(hash, provider.Model.Id);
        foreach (var instruction in instructions)
            Append(hash, instruction);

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