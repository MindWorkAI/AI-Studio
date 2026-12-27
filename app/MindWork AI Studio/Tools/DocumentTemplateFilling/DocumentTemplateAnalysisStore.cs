using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

using AIStudio.Tools.Word;

namespace AIStudio.Tools.DocumentTemplateFilling;

/// <summary>
/// Keeps the analyses of Word templates in the data folder, one file per template file.
/// </summary>
/// <remarks>
/// An analysis costs a request to a model, so AI Studio makes it once per template file and keeps it. Whatever cannot be
/// read is analyzed again. A backup takes the analyses along, so that somebody who moves to another computer does not pay
/// for them again: they are named after the content of the template file, not after its place. An analysis which nobody
/// used for UNUSED_DAYS days goes, since templates come and go: at every start of the app, see
/// DocumentTemplateAnalysisCleanupService, and after every new analysis. Deleting a template forgets its analysis at once.
/// </remarks>
internal static class DocumentTemplateAnalysisStore
{
    /// <summary>
    /// The folder of the analyses below the data folder.
    /// </summary>
    public const string DIRECTORY = "documentTemplateAnalyses";

    /// <summary>
    /// After how many days without use an analysis goes.
    /// </summary>
    public const int UNUSED_DAYS = 90;

    /// <summary>
    /// How long a use keeps the date of the last use, so that not every export writes the file again.
    /// </summary>
    private static readonly TimeSpan USE_PRECISION = TimeSpan.FromDays(1);

    /// <summary>
    /// The options of the stored files: readable for people who look into the data folder, with the kinds by name.
    /// </summary>
    /// <remarks>
    /// The relaxed encoder is fine here, because nothing embeds these files into HTML.
    /// </remarks>
    internal static readonly JsonSerializerOptions OPTIONS = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
        TypeInfoResolver = DocumentTemplateAnalysisJsonContext.Default,
    }.AsReadOnly();

    /// <summary>
    /// Loads the analysis of a template file, when it still fits the outline AI Studio reads from the file.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    /// <param name="fileHash">The SHA-256 of the template file, as lowercase hexadecimal digits.</param>
    /// <param name="fingerprints">The fingerprints of the slots of the outline, by the IDs of the slots.</param>
    /// <param name="now">The current time, which becomes the time of the last use.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The analysis; null when there is none, or it does not fit the outline.</returns>
    public static async Task<DocumentTemplateAnalysis?> TryLoadAsync(string dataDirectory, string fileHash, IReadOnlyDictionary<string, string> fingerprints, DateTimeOffset now, ILogger logger, CancellationToken token)
    {
        var path = PathOf(dataDirectory, fileHash);
        if (!File.Exists(path))
            return null;

        DocumentTemplateAnalysis? analysis;
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4_096, FileOptions.Asynchronous);
            analysis = await JsonSerializer.DeserializeAsync<DocumentTemplateAnalysis>(stream, OPTIONS, token);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "The stored analysis of a document template cannot be read, so the template gets analyzed again.");
            return null;
        }

        if (analysis is null || analysis.Version != WordTemplateOutline.VERSION)
            return null;

        if (!IsWhole(analysis))
        {
            logger.LogWarning("The stored analysis of a document template lacks parts, so the template gets analyzed again.");
            return null;
        }

        if (analysis.Fingerprints.Count != fingerprints.Count || fingerprints.Any(pair => !analysis.Fingerprints.TryGetValue(pair.Key, out var stored) || stored != pair.Value))
        {
            logger.LogInformation("The stored analysis of a document template no longer fits the template, so the template gets analyzed again.");
            return null;
        }

        if (now - analysis.LastUsed > USE_PRECISION)
        {
            analysis.LastUsed = now;
            await SaveAsync(dataDirectory, fileHash, analysis, logger, token);
        }

        return analysis;
    }

    /// <summary>
    /// Keeps the analysis of a template file, and removes the analyses which nobody used for a long time.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    /// <param name="fileHash">The SHA-256 of the template file, as lowercase hexadecimal digits.</param>
    /// <param name="analysis">The analysis.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    public static async Task SaveAsync(string dataDirectory, string fileHash, DocumentTemplateAnalysis analysis, ILogger logger, CancellationToken token)
    {
        var path = PathOf(dataDirectory, fileHash);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await AtomicFile.WriteJsonAsync(path, analysis, OPTIONS, token, logger: logger);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Without the file, the next export analyzes the template again; nothing else is lost:
            logger.LogWarning(exception, "The analysis of a document template cannot be stored.");
        }
    }

    /// <summary>
    /// Forgets the analysis of a template file, so that the next export analyzes the template again.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    /// <param name="fileHash">The SHA-256 of the template file, as lowercase hexadecimal digits.</param>
    /// <returns>Whether there was an analysis to forget.</returns>
    public static bool Forget(string dataDirectory, string fileHash)
    {
        var path = PathOf(dataDirectory, fileHash);
        if (!File.Exists(path))
            return false;

        File.Delete(path);
        return true;
    }

    /// <summary>
    /// Removes the analyses which nobody used for UNUSED_DAYS days, and those which cannot be read.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    /// <param name="now">The current time.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>How many analyses went.</returns>
    public static async Task<int> RemoveUnusedAsync(string dataDirectory, DateTimeOffset now, ILogger logger, CancellationToken token)
    {
        var folder = Path.Combine(dataDirectory, DIRECTORY);
        if (!Directory.Exists(folder))
            return 0;

        var removed = 0;
        foreach (var path in Directory.EnumerateFiles(folder, "*.json"))
        {
            DocumentTemplateAnalysis? analysis = null;
            try
            {
                await using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4_096, FileOptions.Asynchronous))
                    analysis = await JsonSerializer.DeserializeAsync<DocumentTemplateAnalysis>(stream, OPTIONS, token);
            }
            catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
            {
                // A file which cannot be read is of no use; it goes below.
            }

            if (analysis is not null && now - analysis.LastUsed <= TimeSpan.FromDays(UNUSED_DAYS))
                continue;

            try
            {
                File.Delete(path);
                removed++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "An old analysis of a document template cannot be removed.");
            }
        }

        if (removed > 0)
            logger.LogInformation("Removed {Count} analyses of document templates which nobody used for {Days} days.", removed, UNUSED_DAYS);

        return removed;
    }

    /// <summary>
    /// Whether a stored analysis holds all its parts.
    /// </summary>
    /// <remarks>
    /// The JSON of a file which somebody changed by hand may hold null where the types allow none, e.g.,
    /// <c>"fingerprints": null</c>, and an export would fail on it rather than analyze the template again.
    /// </remarks>
    private static bool IsWhole(DocumentTemplateAnalysis analysis)
    {
        // ReSharper disable RedundantAlwaysMatchSubpattern
        return analysis is { Fingerprints: not null, Structure: { DocumentKind: not null, Slots: not null, Regions: not null, Placeholders: not null, Collections: not null } };
        // ReSharper restore RedundantAlwaysMatchSubpattern
    }

    /// <summary>
    /// Returns the path of the analysis of a template file.
    /// </summary>
    /// <exception cref="ArgumentException">When the hash is no SHA-256 in lowercase hexadecimal digits, which would make up another path.</exception>
    private static string PathOf(string dataDirectory, string fileHash)
    {
        if (fileHash.Length != 64 || !fileHash.All(char.IsAsciiHexDigitLower))
            throw new ArgumentException("The hash of a template file has to be a SHA-256 in lowercase hexadecimal digits.", nameof(fileHash));

        return Path.Combine(dataDirectory, DIRECTORY, $"{fileHash}.json");
    }
}