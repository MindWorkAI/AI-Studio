using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

using AIStudio.Settings;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

/// <summary>
/// Keeps the papers which a model read in a folder of AI Studio, so that nobody has to load them again.
/// </summary>
/// <remarks>
/// A model reads a long paper in several parts, comes back to it with later questions, and meets it again in other chats.
/// The services which hold the papers allow only few requests, so a paper stays until nobody used it for UNUSED_DAYS
/// days.<br/><br/>
///
/// Only papers which everybody may read belong here, never one which a license or an organization keeps to a few people:
/// the cache does not know who asks.<br/><br/>
///
/// Each database has a folder of its own. A paper takes up to three files there, named after its ID, so that people who look
/// into the folder find it: the text of its web version, its PDF file, and a JSON file with what is known about it. Without
/// the JSON file, there is no paper. A file gets its name only once it lies there as a whole, so a crash leaves a file
/// behind, but never half a paper.<br/><br/>
///
/// The time of the last use is the modification time of the files, so nothing has to open them to tell it. Whatever nobody
/// used goes at the next start of the app, see UnusedFilesCleanupService, or earlier when the cache grows too large. A
/// backup leaves the folder out, since AI Studio loads every paper again.<br/><br/>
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
    /// After how many days without use a paper goes.
    /// </summary>
    public const int UNUSED_DAYS = 30;

    /// <summary>
    /// How large the cache gets at most, in bytes, over all databases. What nobody used for the longest time goes first.
    /// </summary>
    private const long MAX_BYTES = 2L * 1024 * 1024 * 1024;

    /// <summary>
    /// For how many hours a version counts as the latest one after its database said so.
    /// </summary>
    /// <remarks>
    /// Authors rarely change a paper, and hardly ever while somebody reads it. So nobody asks for the version with every part.
    /// </remarks>
    internal const int LATEST_VERSION_HOURS = 24;

    private const string DESCRIPTION_EXTENSION = ".json";

    /// <summary>
    /// What stands behind the name of a file which is not there as a whole yet.
    /// </summary>
    private const string INCOMPLETE_EXTENSION = ".part";

    /// <summary>
    /// The options of the JSON files: readable for people who look into the data folder.
    /// </summary>
    /// <remarks>
    /// The relaxed encoder is fine here, because nothing embeds these files into HTML. A type which only a newer version
    /// knows makes the description unreadable, and the paper is loaded again.
    /// </remarks>
    internal static readonly JsonSerializerOptions OPTIONS = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<BibliographicReferenceType>() },
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = StoredPaperJsonContext.Default,
    }.AsReadOnly();

    private readonly ILogger<ScholarlyDocumentCache> logger;
    private readonly TimeProvider timeProvider;
    private readonly Func<string> findDirectory;
    private readonly long maxBytes;

    /// <summary>
    /// Lets one paper in at a time, so that two forms of the same paper end up in one JSON file.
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
    /// Finds a paper. Whoever reads one of its files says so, see MarkAsUsed.
    /// </summary>
    /// <param name="databaseKey">The database of the paper, see IScholarlyBackend.SettingsGroup.</param>
    /// <param name="id">The ID of the paper, see Publication.Id.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The paper with the forms which are there, or null when the cache does not know it.</returns>
    public async Task<CachedPaper?> TryFindAsync(string databaseKey, string id, CancellationToken token)
    {
        // Somebody may have changed the file by hand, and the names of two IDs may be the same. The ID in the file decides:
        var paper = await this.TryReadAsync(this.PathOf(databaseKey, id), token);
        return paper?.Publication.Id == id ? paper : null;
    }

    /// <summary>
    /// Finds all papers whose IDs start alike, such as the versions of the same paper.
    /// </summary>
    /// <param name="databaseKey">The database of the papers, see IScholarlyBackend.SettingsGroup.</param>
    /// <param name="idStart">How the IDs start. Other papers may start like this as well, so the caller checks what it gets.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task<IReadOnlyList<CachedPaper>> FindAllAsync(string databaseKey, string idStart, CancellationToken token)
    {
        var pathStart = this.PathOf(databaseKey, idStart);
        var directory = new DirectoryInfo(Path.GetDirectoryName(pathStart)!);
        if (!directory.Exists)
            return [];

        var papers = new List<CachedPaper>();
        foreach (var file in directory.EnumerateFiles($"{Path.GetFileName(pathStart)}*{DESCRIPTION_EXTENSION}"))
        {
            // A copy which somebody made of a file has another name than its paper:
            if (await this.TryReadAsync(Path.ChangeExtension(file.FullName, null), token) is { } paper && Path.GetFileNameWithoutExtension(file.Name) == FileNameOf(paper.Publication.Id))
                papers.Add(paper);
        }

        return papers;
    }

    /// <summary>
    /// Whether a version still counts as the latest one, so that nobody has to ask the database.
    /// </summary>
    /// <param name="paper">The paper.</param>
    public bool IsLatestVersion(CachedPaper paper) => paper.LatestAsOf is { } latestAsOf && (this.timeProvider.GetUtcNow() - latestAsOf).Duration() < TimeSpan.FromHours(LATEST_VERSION_HOURS);

    /// <summary>
    /// Notes that the database just named a version as the latest one. Does nothing when the cache does not hold it.
    /// </summary>
    /// <param name="databaseKey">The database of the paper, see IScholarlyBackend.SettingsGroup.</param>
    /// <param name="id">The ID of the paper with its version, see Publication.Id.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task NoteLatestVersionAsync(string databaseKey, string id, CancellationToken token)
    {
        await this.changing.WaitAsync(token);
        try
        {
            if (await this.TryFindAsync(databaseKey, id, token) is { } paper)
                await this.WriteAsync(this.PathOf(databaseKey, id), paper with { LatestAsOf = this.timeProvider.GetUtcNow() }, token);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The next question for the latest version asks the database again; nothing else is lost:
            this.logger.LogWarning(exception, "AI Studio cannot note which version of a paper is the latest one.");
        }
        finally
        {
            this.changing.Release();
        }
    }

    /// <summary>
    /// Reads what is known about a paper, or returns null when there is nothing, or not all of it.
    /// </summary>
    private async Task<CachedPaper?> TryReadAsync(string path, CancellationToken token)
    {
        if (!File.Exists(path + DESCRIPTION_EXTENSION))
            return null;

        StoredPaper? stored;
        try
        {
            await using var stream = new FileStream(path + DESCRIPTION_EXTENSION, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4_096, FileOptions.Asynchronous);
            stored = await JsonSerializer.DeserializeAsync<StoredPaper>(stream, OPTIONS, token);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            this.logger.LogWarning(exception, "What AI Studio stored about a paper cannot be read, so the paper is loaded again.");
            return null;
        }

        if (stored?.Publication is not { } publication || !IsWhole(publication))
        {
            this.logger.LogWarning("What AI Studio stored about a paper lacks parts, so the paper is loaded again.");
            return null;
        }

        return new(publication, stored.License, stored.HasNoWebVersion, stored.LatestAsOf, FindFile(path, PaperLibrary.MARKDOWN_EXTENSION), FindFile(path, PaperLibrary.PDF_EXTENSION));
    }

    /// <summary>
    /// Writes what is known about a paper next to its files.
    /// </summary>
    private async Task WriteAsync(string path, CachedPaper paper, CancellationToken token)
    {
        var stored = new StoredPaper
        {
            Publication = paper.Publication,
            License = paper.License,
            HasNoWebVersion = paper.HasNoWebVersion,
            LatestAsOf = paper.LatestAsOf,
        };

        await AtomicFile.WriteJsonAsync(path + DESCRIPTION_EXTENSION, stored, OPTIONS, token, logger: this.logger);
        UnusedFiles.MarkAsUsed(path + DESCRIPTION_EXTENSION, this.timeProvider.GetUtcNow(), this.logger);
    }

    /// <summary>
    /// Notes that somebody reads a file of a paper, so that it stays for another while.
    /// </summary>
    /// <param name="filePath">The file, see CachedPaper.</param>
    public void MarkAsUsed(string filePath)
    {
        var now = this.timeProvider.GetUtcNow();
        UnusedFiles.MarkAsUsed(filePath, now, this.logger);
        UnusedFiles.MarkAsUsed(Path.ChangeExtension(filePath, DESCRIPTION_EXTENSION), now, this.logger);
    }

    /// <summary>
    /// Takes a form of a paper in, and makes room for it.
    /// </summary>
    /// <remarks>
    /// Two chats may load the same paper at once. The one which comes second gets the file of the first, since somebody may be
    /// reading it already.
    /// </remarks>
    /// <param name="databaseKey">The database of the paper, see IScholarlyBackend.SettingsGroup.</param>
    /// <param name="publication">What the database says about the paper, unfiltered.</param>
    /// <param name="license">The web address of the license, or null when the database does not say.</param>
    /// <param name="filePath">The file with the full text. It moves into the cache, so it is gone afterward.</param>
    /// <param name="fileExtension">The extension which names the form, see PaperLibrary.</param>
    /// <param name="hasNoWebVersion">Whether the database turned out to have the paper only as a document.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The paper in the cache.</returns>
    /// <exception cref="ArgumentException">When the publication lacks its ID, or the extension names no form of a paper.</exception>
    /// <exception cref="IOException">When the file cannot be moved, e.g., since the disk is full. It then stays where it is.</exception>
    public async Task<CachedPaper> AddAsync(string databaseKey, Publication publication, string? license, string filePath, string fileExtension, bool hasNoWebVersion, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publication.Id);
        if (fileExtension is not (PaperLibrary.MARKDOWN_EXTENSION or PaperLibrary.PDF_EXTENSION))
            throw new ArgumentException($"'{fileExtension}' is no extension for the full text of a paper.", nameof(fileExtension));

        await this.changing.WaitAsync(token);
        try
        {
            var path = this.PathOf(databaseKey, publication.Id);
            var target = path + fileExtension;
            var paperBefore = await this.TryFindAsync(databaseKey, publication.Id, token);
            if (paperBefore is not null && File.Exists(target))
                File.Delete(filePath);
            else
            {
                // Moving a file to another drive copies it, so its name comes last:
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(filePath, target + INCOMPLETE_EXTENSION, overwrite: true);
                File.Move(target + INCOMPLETE_EXTENSION, target, overwrite: true);
            }

            var webVersionPath = FindFile(path, PaperLibrary.MARKDOWN_EXTENSION);
            var paper = new CachedPaper(
                publication,
                license ?? paperBefore?.License,
                webVersionPath is null && (hasNoWebVersion || paperBefore is { HasNoWebVersion: true }),
                paperBefore?.LatestAsOf,
                webVersionPath,
                FindFile(path, PaperLibrary.PDF_EXTENSION));

            await this.WriteAsync(path, paper, token);
            this.MarkAsUsed(target);
            this.MakeRoom(path, token);
            return paper;
        }
        finally
        {
            this.changing.Release();
        }
    }

    /// <summary>
    /// Removes the papers which nobody used for UNUSED_DAYS days, and the forms of a paper which nobody read for as long.
    /// </summary>
    /// <param name="directory">The folder of the cache; it does not have to exist.</param>
    /// <param name="now">The current time.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>How many files went.</returns>
    public static int RemoveUnused(string directory, DateTimeOffset now, ILogger logger, CancellationToken token)
    {
        if (!Directory.Exists(directory))
            return 0;

        // No file belongs next to the folders of the databases, so whatever lies there goes as well:
        return Directory.GetDirectories(directory).Append(directory).Sum(folder => UnusedFiles.Remove(folder, TimeSpan.FromDays(UNUSED_DAYS), now, logger, token));
    }

    /// <summary>
    /// Removes the papers which nobody used for a while, and then those unused for the longest time until the rest fits.
    /// </summary>
    /// <param name="pathToKeep">The path of the paper which just came in, without an extension.</param>
    /// <param name="token">The cancellation token.</param>
    private void MakeRoom(string pathToKeep, CancellationToken token)
    {
        var directory = this.findDirectory();
        RemoveUnused(directory, this.timeProvider.GetUtcNow(), this.logger, token);

        // By the name of the paper, over all databases. Whatever a crash left behind counts and goes as well:
        var papers = new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories)
            .GroupBy(file => Path.ChangeExtension(file.FullName, null), StringComparer.Ordinal)
            .OrderBy(files => files.Max(file => file.LastWriteTimeUtc))
            .ToList();

        var size = papers.Sum(files => files.Sum(file => file.Length));
        var removed = 0;
        foreach (var files in papers)
        {
            if (size <= this.maxBytes)
                break;

            if (files.Key == Path.GetFullPath(pathToKeep))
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

    private static string? FindFile(string path, string extension) => File.Exists(path + extension) ? path + extension : null;

    /// <summary>
    /// Whether the stored description lacks nothing the tools rely on.
    /// </summary>
    /// <remarks>
    /// The JSON of a file which somebody changed by hand may hold null where the types allow none, e.g.,
    /// <c>"authors": null</c>, and a tool would fail on it rather than load the paper again.
    /// </remarks>
    private static bool IsWhole(Publication publication)
    {
        // ReSharper disable RedundantAlwaysMatchSubpattern, ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        return publication is { Id: not null, Address: not null, Title: not null, Abstract: not null, Authors: not null }
            && publication.Authors.All(author => author is not null);
        // ReSharper restore RedundantAlwaysMatchSubpattern, ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
    }

    /// <summary>
    /// Returns the path of the files of a paper, without their extensions.
    /// </summary>
    private string PathOf(string databaseKey, string id) => Path.Join(this.findDirectory(), databaseKey, FileNameOf(id));

    /// <summary>
    /// Turns the ID of a paper into the name of its files: without the prefix of the database, and with an underscore for
    /// every sign which a file system may not allow or which would lead to another folder.
    /// </summary>
    private static string FileNameOf(string id) => string.Concat(id.Skip(id.IndexOf(':') + 1).Select(sign => char.IsAsciiLetterOrDigit(sign) || sign is '.' or '-' ? sign : '_'));

    /// <summary>
    /// Returns the folder of the cache below a data folder.
    /// </summary>
    /// <param name="dataDirectory">The data folder.</param>
    public static string DirectoryIn(string dataDirectory) => Path.Join(dataDirectory, DIRECTORY);

    private static string FindDirectoryOfTheApp() => DirectoryIn(SettingsManager.DataDirectory ?? throw new InvalidOperationException("The data folder of AI Studio is not set yet."));
}