using System.Security.Cryptography;
using System.Text;

namespace AIStudio.Settings;

/// <summary>
/// Derives the IDs of the document templates which AI Studio creates itself, rather than a user or an organization.
/// </summary>
/// <remarks>
/// Such an ID follows from what the template stands for, so that the same input gives the same template again
/// instead of a second one. It is a UUID of version 8 built from SHA-256, like BflPersonId, and so an ordinary ID
/// of a document template, which nothing tells apart from a random one.
/// </remarks>
public static class DocumentTemplateIds
{
    /// <summary>
    /// What comes before every input, so that these IDs never meet those of other kinds.
    /// </summary>
    private const string NAMESPACE = "format-template/";

    /// <summary>
    /// Gets the ID of the document template which the settings migration creates for the PowerPoint template a user
    /// chose in the Slide Assistant before it chose among the document templates.
    /// </summary>
    /// <param name="path">The path of the file, as the settings stored it.</param>
    public static string OfFormerSlideTemplate(string path) => Of($"former-slide-template/{path}");

    /// <summary>
    /// Gets the ID of the document template which a configuration plugin gets for the path of a PowerPoint template
    /// it gives the Slide Assistant in the setting of AI Studio v26.11.1, see FormerSlideTemplatePath.
    /// </summary>
    /// <param name="configPluginId">The ID of the configuration plugin.</param>
    /// <param name="path">The path of the file, as the plugin states it.</param>
    public static string OfFormerSlideTemplateOfPlugin(Guid configPluginId, string path) => Of($"former-slide-template-of-plugin/{configPluginId}/{path}");

    private static string Of(string input)
    {
        var bytesOfInput = Encoding.UTF8.GetBytes($"{NAMESPACE}{input}");
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(bytesOfInput, hash);

        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true).ToString();
    }
}