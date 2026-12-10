using System.Text.Encodings.Web;
using System.Text.Json;

using AIStudio.Tools;

namespace AIStudio.Models.Live;

/// <summary>
/// Keeps the context windows the providers stated in the data folder, so that they are known right
/// after the app starts.
/// </summary>
/// <remarks>
/// It is a cache: a backup leaves it out, and a file which cannot be read is as good as none. The
/// providers state the windows again whenever their model list loads, e.g., before every chat round,
/// and what they state then replaces what was kept here.
/// </remarks>
public static class ModelListingsStore
{
    /// <summary>
    /// The file below the data folder.
    /// </summary>
    public const string FILE_NAME = "modelListings.json";

    /// <summary>
    /// The options of the stored file: readable for people who look into the data folder.
    /// </summary>
    /// <remarks>
    /// The relaxed encoder is fine here, because nothing embeds this file into HTML.
    /// </remarks>
    internal static readonly JsonSerializerOptions OPTIONS = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = ModelListingsJsonContext.Default,
    }.AsReadOnly();

    /// <summary>
    /// Loads the windows kept from earlier runs.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The windows, or null when there are none or they cannot be read.</returns>
    public static async Task<StoredModelListings?> TryLoadAsync(string dataDirectory, ILogger logger, CancellationToken token)
    {
        var path = Path.Combine(dataDirectory, FILE_NAME);
        if (!File.Exists(path))
            return null;

        StoredModelListings? stored;
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4_096, FileOptions.Asynchronous);
            stored = await JsonSerializer.DeserializeAsync<StoredModelListings>(stream, OPTIONS, token);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "The stored context windows of the providers cannot be read. They are known again once the providers state them.");
            return null;
        }

        // A file somebody changed by hand may hold null where the types allow none, e.g., "windows": null:
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (stored is null || stored.Version != StoredModelListings.CURRENT_VERSION || stored.Windows is null)
            return null;

        return stored;
    }

    /// <summary>
    /// Keeps the windows for the next runs.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    /// <param name="stored">The windows.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    public static async Task SaveAsync(string dataDirectory, StoredModelListings stored, ILogger logger, CancellationToken token)
    {
        var path = Path.Combine(dataDirectory, FILE_NAME);
        try
        {
            await AtomicFile.WriteJsonAsync(path, stored, OPTIONS, token, logger: logger);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Without the file, the windows are known again once the providers state them; nothing else is lost:
            logger.LogWarning(exception, "The context windows of the providers cannot be stored.");
        }
    }
}