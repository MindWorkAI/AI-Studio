using System.Text.Encodings.Web;
using System.Text.Json;

using AIStudio.AIOperations.ImageDescription;

namespace AIStudio.Tools.ImageDescriptions;

/// <summary>
/// Keeps the descriptions of images and the answers to questions about them in the data folder, one file for each.
/// </summary>
/// <remarks>
/// Each of them costs a request to a model, and the AI of a chat often comes back to the same image. One which nobody
/// used for UNUSED_DAYS days goes at the next start of the app, see UnusedFilesCleanupService. A backup takes them along,
/// so that somebody who moves to another computer does not pay for them again.<br/><br/>
///
/// An answer lies in a file of its own rather than next to the description, so that two chats which ask about the same
/// image at once do not overwrite the answer of the other.<br/><br/>
///
/// The files hold what the model wrote before the filter against prompt injections saw it. The filter runs with every
/// use instead: an improved filter then covers older descriptions as well, and a file which somebody changed by hand
/// does not get around it.
/// </remarks>
internal static class ImageDescriptionStore
{
    /// <summary>
    /// The folder of the descriptions and the answers below the data folder.
    /// </summary>
    public const string DIRECTORY = "imageDescriptions";

    /// <summary>
    /// After how many days without use a description or an answer goes.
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
    /// <param name="key">The key of the description, see ImageDescriptionKey.OfDescription.</param>
    /// <param name="now">The current time.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The description, unfiltered; null when there is none, or it cannot be read.</returns>
    public static async Task<DescribedImage?> TryLoadDescriptionAsync(string dataDirectory, string key, DateTimeOffset now, ILogger logger, CancellationToken token) =>
        (await TryLoadAsync<StoredImageDescription>(dataDirectory, key, IsWhole, now, logger, token))?.Image;

    /// <summary>
    /// Loads the answer to a question about an image, and notes that somebody used it.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    /// <param name="key">The key of the answer, see ImageDescriptionKey.OfAnswer.</param>
    /// <param name="now">The current time.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The answer, unfiltered; null when there is none, or it cannot be read.</returns>
    public static async Task<string?> TryLoadAnswerAsync(string dataDirectory, string key, DateTimeOffset now, ILogger logger, CancellationToken token) =>
        (await TryLoadAsync<StoredImageAnswer>(dataDirectory, key, stored => !string.IsNullOrWhiteSpace(stored.Answer), now, logger, token))?.Answer;

    /// <summary>
    /// Keeps a description.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    /// <param name="key">The key of the description, see ImageDescriptionKey.OfDescription.</param>
    /// <param name="description">The description, unfiltered.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    public static Task SaveDescriptionAsync(string dataDirectory, string key, StoredImageDescription description, ILogger logger, CancellationToken token) =>
        SaveAsync(dataDirectory, key, description, logger, token);

    /// <summary>
    /// Keeps the answer to a question about an image.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    /// <param name="key">The key of the answer, see ImageDescriptionKey.OfAnswer.</param>
    /// <param name="answer">The answer, unfiltered.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    public static Task SaveAnswerAsync(string dataDirectory, string key, StoredImageAnswer answer, ILogger logger, CancellationToken token) =>
        SaveAsync(dataDirectory, key, answer, logger, token);

    private static async Task<T?> TryLoadAsync<T>(string dataDirectory, string key, Func<T, bool> isWhole, DateTimeOffset now, ILogger logger, CancellationToken token) where T : class
    {
        var path = PathOf(dataDirectory, key);
        if (!File.Exists(path))
            return null;

        T? stored;
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4_096, FileOptions.Asynchronous);
            stored = await JsonSerializer.DeserializeAsync<T>(stream, OPTIONS, token);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "What AI Studio stored about an image cannot be read, so a model sees the image again.");
            return null;
        }

        if (stored is null || !isWhole(stored))
        {
            logger.LogWarning("What AI Studio stored about an image lacks parts, so a model sees the image again.");
            return null;
        }

        UnusedFiles.MarkAsUsed(path, now, logger);
        return stored;
    }

    private static async Task SaveAsync<T>(string dataDirectory, string key, T content, ILogger logger, CancellationToken token)
    {
        var path = PathOf(dataDirectory, key);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await AtomicFile.WriteJsonAsync(path, content, OPTIONS, token, logger: logger);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Without the file, the next request about the image asks the model again; nothing else is lost:
            logger.LogWarning(exception, "What a model said about an image cannot be stored.");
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
        return stored is { Image: { Objects: not null, Text: not null } image }
            && !string.IsNullOrWhiteSpace(image.Description)
            && image.Objects.All(entry => entry is { Name: not null, Count: not null, Details: not null });
        // ReSharper restore RedundantAlwaysMatchSubpattern
    }

    /// <summary>
    /// Returns the path of a description or an answer.
    /// </summary>
    /// <exception cref="ArgumentException">When the key is no SHA-256 in lowercase hexadecimal digits, which would make up another path.</exception>
    private static string PathOf(string dataDirectory, string key)
    {
        if (key.Length != 64 || !key.All(char.IsAsciiHexDigitLower))
            throw new ArgumentException("The key of what is stored about an image has to be a SHA-256 in lowercase hexadecimal digits.", nameof(key));

        return Path.Combine(dataDirectory, DIRECTORY, $"{key}.json");
    }
}