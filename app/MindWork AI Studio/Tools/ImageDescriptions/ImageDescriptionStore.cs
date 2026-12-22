using System.Text.Encodings.Web;
using System.Text.Json;

using AIStudio.AIOperations.ImageDescription;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Keeps the descriptions of images in the data folder, one file per description.
/// </summary>
/// <remarks>
/// A description costs a request to a model, and the AI of a chat often comes back to the same image. A description
/// which nobody used for UNUSED_DAYS days goes at the next start of the app, see UnusedFilesCleanupService. A backup
/// takes the descriptions along, so that somebody who moves to another computer does not pay for them again.<br/><br/>
///
/// The files hold what the model wrote before the filter against prompt injections saw it. The filter runs with every
/// use instead: an improved filter then covers older descriptions as well, and a file which somebody changed by hand
/// does not get around it.
/// </remarks>
internal static class ImageDescriptionStore
{
    /// <summary>
    /// The folder of the descriptions below the data folder.
    /// </summary>
    public const string DIRECTORY = "imageDescriptions";

    /// <summary>
    /// After how many days without use a description goes.
    /// </summary>
    public const int UNUSED_DAYS = 30;

    /// <summary>
    /// The options of the stored files: readable for people who look into the data folder.
    /// </summary>
    /// <remarks>
    /// The relaxed encoder is fine here, because nothing embeds these files into HTML.
    /// </remarks>
    internal static readonly JsonSerializerOptions OPTIONS = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = ImageDescriptionStoreJsonContext.Default,
    }.AsReadOnly();

    /// <summary>
    /// Loads a description, and notes that somebody used it.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    /// <param name="key">The key of the request, see ImageDescriptionKey.</param>
    /// <param name="now">The current time.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The description, unfiltered; null when there is none, or it cannot be read.</returns>
    public static async Task<DescribedImage?> TryLoadAsync(string dataDirectory, string key, DateTimeOffset now, ILogger logger, CancellationToken token)
    {
        var path = PathOf(dataDirectory, key);
        if (!File.Exists(path))
            return null;

        StoredImageDescription? stored;
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4_096, FileOptions.Asynchronous);
            stored = await JsonSerializer.DeserializeAsync<StoredImageDescription>(stream, OPTIONS, token);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "The stored description of an image cannot be read, so the image gets described again.");
            return null;
        }

        if (stored is null || !IsWhole(stored))
        {
            logger.LogWarning("The stored description of an image lacks parts, so the image gets described again.");
            return null;
        }

        UnusedFiles.MarkAsUsed(path, now, logger);
        return stored.Image;
    }

    /// <summary>
    /// Keeps a description.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    /// <param name="key">The key of the request, see ImageDescriptionKey.</param>
    /// <param name="description">The description, unfiltered.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    public static async Task SaveAsync(string dataDirectory, string key, StoredImageDescription description, ILogger logger, CancellationToken token)
    {
        var path = PathOf(dataDirectory, key);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await AtomicFile.WriteJsonAsync(path, description, OPTIONS, token, logger: logger);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Without the file, the next request about the image asks the model again; nothing else is lost:
            logger.LogWarning(exception, "The description of an image cannot be stored.");
        }
    }

    /// <summary>
    /// Whether a stored description holds all its parts.
    /// </summary>
    /// <remarks>
    /// The JSON of a file which somebody changed by hand may hold null where the types allow none, e.g.,
    /// <c>"objects": null</c>, and a request would fail on it rather than describe the image again.
    /// </remarks>
    private static bool IsWhole(StoredImageDescription stored)
    {
        // ReSharper disable RedundantAlwaysMatchSubpattern
        return stored is { Image: { Objects: not null, Text: not null, Answer: not null } image }
            && !string.IsNullOrWhiteSpace(image.Description)
            && image.Objects.All(entry => entry is { Name: not null, Count: not null, Details: not null });
        // ReSharper restore RedundantAlwaysMatchSubpattern
    }

    /// <summary>
    /// Returns the path of a description.
    /// </summary>
    /// <exception cref="ArgumentException">When the key is no SHA-256 in lowercase hexadecimal digits, which would make up another path.</exception>
    private static string PathOf(string dataDirectory, string key)
    {
        if (key.Length != 64 || !key.All(char.IsAsciiHexDigitLower))
            throw new ArgumentException("The key of the description of an image has to be a SHA-256 in lowercase hexadecimal digits.", nameof(key));

        return Path.Combine(dataDirectory, DIRECTORY, $"{key}.json");
    }
}