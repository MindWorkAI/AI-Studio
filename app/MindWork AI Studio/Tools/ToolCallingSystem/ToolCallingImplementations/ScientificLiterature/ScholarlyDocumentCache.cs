using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

using AIStudio.Settings;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Keeps the full texts of papers for a while, so that a question about a paper read before does not load it again.
/// </summary>
/// <remarks>
/// A model reads a long paper in several parts and comes back to it with later questions. The services which hold the papers
/// allow only few requests, so the file stays for KEPT_DAYS days after it was loaded.<br/><br/>
///
/// Only papers which everybody may read belong here, never one which a license or an organization keeps to a few people:
/// the cache does not know who asks.<br/><br/>
///
/// Each paper takes two files named after the hash of its ID: the full text, and a JSON file with what is known about the
/// paper. The JSON file comes last and makes the paper valid, so a crash in between leaves a file behind, but never half a
/// paper. The age of a paper is the modification time of its files, so nothing has to open them to tell it. A paper goes at
/// the next start of the app after its time, see UnusedFilesCleanupService, or earlier when the cache grows too large. A
/// backup leaves the folder out, since AI Studio loads every paper again.<br/><br/>
///
/// A paper takes two more files when somebody wanted its document, such as the PDF file, see PaperReference.WantsDocument.
/// Everybody else goes on reading the other form.<br/><br/>
///
/// What the files hold passed no filter against prompt injections. The filter runs with every use instead: an improved
/// filter then covers older files as well, and a file which somebody changed by hand does not get around it.
/// </remarks>
internal sealed class ScholarlyDocumentCache
{
    /// <summary>
    /// The folder of the cache below the data folder.
    /// </summary>
    public const string DIRECTORY = "scholarlyCache";

    /// <summary>
    /// For how many days a paper stays after it was loaded.
    /// </summary>
    public const int KEPT_DAYS = 7;

    /// <summary>
    /// How large the cache gets at most, in bytes. The papers loaded first go first.
    /// </summary>
    private const long MAX_BYTES = 512L * 1024 * 1024;

    private const string DESCRIPTION_EXTENSION = ".json";

    private const int MAX_EXTENSION_LENGTH = 10;

    /// <summary>
    /// The options of the JSON files: readable for people who look into the data folder.
    /// </summary>
    /// <remarks>
    /// The relaxed encoder is fine here, because nothing embeds these files into HTML.
    /// </remarks>
    internal static readonly JsonSerializerOptions OPTIONS = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = StoredPaperJsonContext.Default,
    }.AsReadOnly();

    private readonly ILogger<ScholarlyDocumentCache> logger;
    private readonly TimeProvider timeProvider;
    private readonly Func<string> findDirectory;
    private readonly long maxBytes;

    /// <summary>
    /// Lets one paper in at a time, so that nobody takes the file of a paper whose JSON file is still missing for a leftover.
    /// </summary>
    private readonly SemaphoreSlim changing = new(1, 1);

    /// <summary>
    /// Creates the cache of the app.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public ScholarlyDocumentCache(ILogger<ScholarlyDocumentCache> logger) : this(logger, TimeProvider.System, FindDirectoryOfTheApp, MAX_BYTES)
    {
    }

    /// <summary>
    /// Creates a cache in a folder of its own, for tests.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="timeProvider">The clock.</param>
    /// <param name="findDirectory">Returns the folder of the cache.</param>
    /// <param name="maxBytes">How large the cache gets at most, in bytes.</param>
    internal ScholarlyDocumentCache(ILogger<ScholarlyDocumentCache> logger, TimeProvider timeProvider, Func<string> findDirectory, long maxBytes)
    {
        this.logger = logger;
        this.timeProvider = timeProvider;
        this.findDirectory = findDirectory;
        this.maxBytes = maxBytes;
    }

    /// <summary>
    /// Finds a paper.
    /// </summary>
    /// <param name="id">The ID of the paper, see Publication.Id.</param>
    /// <param name="isWantedDocument">Whether the document is meant which somebody wanted instead of the form read otherwise.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The paper, or null when the cache does not hold it, or not anymore.</returns>
    public async Task<CachedPaper?> TryFindAsync(string id, bool isWantedDocument, CancellationToken token)
    {
        var directory = this.findDirectory();
        var key = KeyOf(id, isWantedDocument);
        var description = new FileInfo(Path.Join(directory, key + DESCRIPTION_EXTENSION));
        if (!description.Exists || this.timeProvider.GetUtcNow().UtcDateTime - description.LastWriteTimeUtc > TimeSpan.FromDays(KEPT_DAYS))
            return null;

        StoredPaper? stored;
        try
        {
            await using var stream = new FileStream(description.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4_096, FileOptions.Asynchronous);
            stored = await JsonSerializer.DeserializeAsync<StoredPaper>(stream, OPTIONS, token);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            this.logger.LogWarning(exception, "What AI Studio stored about a paper cannot be read, so the paper is loaded again.");
            return null;
        }

        // Somebody may have changed the file by hand. The ID tells whether it still belongs to the paper, and the extension
        // must not lead to another file:
        if (stored?.Publication is not { } publication || !IsWhole(publication, id) || !IsExtension(stored.FileExtension))
        {
            this.logger.LogWarning("What AI Studio stored about a paper lacks parts, so the paper is loaded again.");
            return null;
        }

        var filePath = Path.Join(directory, key + stored.FileExtension);
        return File.Exists(filePath) ? new(publication, stored.License, filePath) : null;
    }

    /// <summary>
    /// Takes a paper in, and makes room for it.
    /// </summary>
    /// <remarks>
    /// Two chats may load the same paper at once. The one which comes second gets the file of the first, since somebody may be
    /// reading it already.
    /// </remarks>
    /// <param name="publication">What the database says about the paper, unfiltered.</param>
    /// <param name="isWantedDocument">Whether the file is the document which somebody wanted instead of the form read otherwise.</param>
    /// <param name="license">The web address of the license, or null when the database does not say.</param>
    /// <param name="filePath">The file with the full text. It moves into the cache, so it is gone afterward.</param>
    /// <param name="fileExtension">The extension which names the format of the file, including the leading dot. Any but the one of the JSON files.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The paper in the cache.</returns>
    /// <exception cref="ArgumentException">When the publication lacks its ID, or the extension is none.</exception>
    /// <exception cref="IOException">When the file cannot be moved, e.g., since the disk is full. It then stays where it is.</exception>
    public async Task<CachedPaper> AddAsync(Publication publication, bool isWantedDocument, string? license, string filePath, string fileExtension, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publication.Id);
        if (!IsExtension(fileExtension))
            throw new ArgumentException($"'{fileExtension}' is no extension for the full text of a paper.", nameof(fileExtension));

        await this.changing.WaitAsync(token);
        try
        {
            if (await this.TryFindAsync(publication.Id, isWantedDocument, token) is { } alreadyThere)
            {
                File.Delete(filePath);
                return alreadyThere;
            }

            var directory = this.findDirectory();
            var key = KeyOf(publication.Id, isWantedDocument);
            var target = new FileInfo(Path.Join(directory, key + fileExtension));

            // Until its JSON file exists, nobody finds the paper. The one of an earlier copy, whose time is over, goes first:
            Directory.CreateDirectory(directory);
            File.Delete(Path.Join(directory, key + DESCRIPTION_EXTENSION));
            File.Move(filePath, target.FullName, overwrite: true);
            target.LastWriteTimeUtc = this.timeProvider.GetUtcNow().UtcDateTime;

            var descriptionPath = Path.Join(directory, key + DESCRIPTION_EXTENSION);
            await AtomicFile.WriteJsonAsync(descriptionPath, new StoredPaper { Publication = publication, License = license, FileExtension = fileExtension }, OPTIONS, token, logger: this.logger);
            File.SetLastWriteTimeUtc(descriptionPath, target.LastWriteTimeUtc);

            this.MakeRoom(directory, key, token);
            return new(publication, license, target.FullName);
        }
        finally
        {
            this.changing.Release();
        }
    }

    /// <summary>
    /// Removes the papers whose time is over, and then those loaded first until the rest fits.
    /// </summary>
    private void MakeRoom(string directory, string keyToKeep, CancellationToken token)
    {
        UnusedFiles.Remove(directory, TimeSpan.FromDays(KEPT_DAYS), this.timeProvider.GetUtcNow(), this.logger, token);

        // By the hash in front of the first dot, so that whatever a crash left behind counts and goes as well:
        var papers = new DirectoryInfo(directory).EnumerateFiles()
            .GroupBy(file => file.Name.Split('.', 2)[0], StringComparer.Ordinal)
            .Select(files => files.ToList())
            .OrderBy(files => files.Min(file => file.LastWriteTimeUtc))
            .ToList();

        var size = papers.Sum(files => files.Sum(file => file.Length));
        var removed = 0;
        foreach (var files in papers)
        {
            if (size <= this.maxBytes)
                break;

            if (files[0].Name.StartsWith(keyToKeep, StringComparison.Ordinal))
                continue;

            try
            {
                // The JSON file first, so that nobody finds a paper whose text is gone already:
                foreach (var file in files.OrderByDescending(file => file.Extension is DESCRIPTION_EXTENSION))
                {
                    var length = file.Length;
                    file.Delete();
                    size -= length;
                }

                removed++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // On Windows, another chat may be reading the paper. It goes with the next one which comes in:
                this.logger.LogWarning(exception, "A paper cannot be removed from the cache.");
            }
        }

        if (removed > 0)
            this.logger.LogInformation("Removed {Count} papers from the cache to make room.", removed);
    }

    /// <summary>
    /// Whether the stored description belongs to the paper and lacks nothing the tools rely on.
    /// </summary>
    /// <remarks>
    /// The JSON of a file which somebody changed by hand may hold null where the types allow none, e.g.,
    /// <c>"authors": null</c>, and a tool would fail on it rather than load the paper again.
    /// </remarks>
    private static bool IsWhole(Publication publication, string id)
    {
        // ReSharper disable RedundantAlwaysMatchSubpattern, ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        return publication.Id == id
            && publication is { Address: not null, Title: not null, Abstract: not null, Authors: not null }
            && publication.Authors.All(author => author is not null);
        // ReSharper restore RedundantAlwaysMatchSubpattern, ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
    }

    private static bool IsExtension(string? extension) => extension is { Length: > 1 and <= MAX_EXTENSION_LENGTH }
        && extension[0] is '.'
        && extension.Skip(1).All(char.IsAsciiLetterOrDigit)
        && !extension.Equals(DESCRIPTION_EXTENSION, StringComparison.OrdinalIgnoreCase);

    private static string KeyOf(string id, bool isWantedDocument) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(isWantedDocument ? $"{id} (document)" : id)));

    /// <summary>
    /// Returns the folder of the cache below a data folder.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    public static string DirectoryIn(string dataDirectory) => Path.Join(dataDirectory, DIRECTORY);

    private static string FindDirectoryOfTheApp() => DirectoryIn(SettingsManager.DataDirectory ?? throw new InvalidOperationException("The data folder of AI Studio is not set yet."));
}