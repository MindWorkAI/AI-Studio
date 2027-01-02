using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Tools.RAG;

namespace AIStudio.Agents.Sessions;

/// <summary>
/// Keeps the materials of an agent session: long texts which the models read page by page.
/// </summary>
/// <remarks>
/// A material is never changed once it is stored. It consists of up to three files in the folder materials of its session,
/// written in this order, so that what has its metadata is complete:
/// <code>
/// m1.md                 the text
/// m1.passages.json      the passages of the sources in the text, when there are any
/// m1.json               everything else, see AgentMaterial
/// </code>
/// </remarks>
/// <param name="storage">The storage of the sessions.</param>
/// <param name="logger">The logger.</param>
public sealed class AgentMaterialStore(AgentStorage storage, ILogger<AgentMaterialStore> logger)
{
    /// <summary>
    /// How many characters a page has at most.
    /// </summary>
    public const int PAGE_SIZE = 16_000;

    /// <summary>
    /// The extension of the file with the text of a material.
    /// </summary>
    public const string TEXT_EXTENSION = ".md";

    private const string DIRECTORY_NAME = "materials";
    private const string PASSAGES_EXTENSION = ".passages.json";
    private const string METADATA_EXTENSION = ".json";

    /// <summary>
    /// Stores a material.
    /// </summary>
    /// <param name="session">The session it belongs to.</param>
    /// <param name="newMaterial">The material.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The stored material, with its ID.</returns>
    public async Task<AgentMaterial> AddAsync(AgentSession session, NewAgentMaterial newMaterial, CancellationToken token = default)
    {
        var material = new AgentMaterial
        {
            Kind = newMaterial.Kind,
            Title = newMaterial.Title,
            Summary = newMaterial.Summary,
            ToolId = newMaterial.ToolId,
            RunId = newMaterial.RunId,
            StepId = newMaterial.StepId,
            CreatedAt = DateTimeOffset.UtcNow,
            CharacterCount = newMaterial.Text.Length,
            Restrictions = newMaterial.Restrictions,
            Sources = [..newMaterial.Sources],
            PassageCount = newMaterial.Passages.Count,
            WebAddressesFromTools = [..newMaterial.WebAddressesFromTools],
        };

        await storage.WriteIntoAsync(session, async sessionDirectory =>
        {
            var directory = Path.Join(sessionDirectory, DIRECTORY_NAME);
            Directory.CreateDirectory(directory);
            material.Id = AgentMaterialId.Of(FindLastNumber(directory) + 1);

            await AtomicFile.WriteTextAsync(Path.Join(directory, material.Id + TEXT_EXTENSION), newMaterial.Text, new UTF8Encoding(false), token, flushToDisk: true);
            if (newMaterial.Passages.Count > 0)
                await AtomicFile.WriteJsonAsync(Path.Join(directory, material.Id + PASSAGES_EXTENSION), Locate(newMaterial.Passages, newMaterial.Text), AgentModeJson.OPTIONS, token, flushToDisk: true);

            await AtomicFile.WriteJsonAsync(Path.Join(directory, material.Id + METADATA_EXTENSION), material, AgentModeJson.OPTIONS, token, flushToDisk: true);
        }, token);

        return material;
    }

    /// <summary>
    /// Finds a material.
    /// </summary>
    /// <remarks>
    /// Whoever hands its text to a model checks its restrictions first.
    /// </remarks>
    /// <param name="key">The session.</param>
    /// <param name="id">The ID, possibly one which a model made up.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The material without its text, or null when there is none with this ID which can be read.</returns>
    public async Task<AgentMaterial?> TryFindAsync(AgentSessionKey key, string id, CancellationToken token = default) =>
        AgentMaterialId.TryGetNumber(id, out var number) ? await this.TryLoadAsync(key, number, token) : null;

    /// <summary>
    /// Lists the materials of a session for somebody who reads nothing of them yet.
    /// </summary>
    /// <param name="key">The session.</param>
    /// <param name="readerRestrictions">What the reader demands so far.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The materials the reader may know about, and how many others there are.</returns>
    public async Task<AgentMaterialList> ListForAsync(AgentSessionKey key, ChatRestrictions readerRestrictions, CancellationToken token = default)
    {
        var directory = this.GetDirectory(key);
        if (!Directory.Exists(directory))
            return new([], 0);

        List<AgentMaterial> materials = [];
        var stricterCount = 0;
        foreach (var number in EnumerateNumbers(directory).Order())
        {
            if (await this.TryLoadAsync(key, number, token) is not { } material)
                continue;

            if (readerRestrictions.IsAtLeastAsStrictAs(material.Restrictions))
                materials.Add(material);
            else
                stricterCount++;
        }

        return new(materials, stricterCount);
    }

    /// <summary>
    /// Reads one page of the text of a material.
    /// </summary>
    /// <remarks>
    /// Goes through the text from its beginning, but keeps only the page in memory. Where a page would end between the two
    /// halves of a surrogate pair, the pair goes onto the next page.
    /// </remarks>
    /// <param name="key">The session.</param>
    /// <param name="material">The material.</param>
    /// <param name="pageNumber">The number of the page, from 1.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The page, or null when the text has no such page or cannot be read.</returns>
    public async Task<AgentMaterialPage?> TryReadPageAsync(AgentSessionKey key, AgentMaterial material, int pageNumber, CancellationToken token = default)
    {
        if (pageNumber < 1 || pageNumber > material.PageCount)
            return null;

        try
        {
            // One character before the page tells whether a surrogate pair begins there, one after it whether another page follows:
            var nominalStart = (pageNumber - 1) * PAGE_SIZE;
            var bufferStart = Math.Max(0, nominalStart - 1);
            var buffer = new char[nominalStart - bufferStart + PAGE_SIZE + 1];

            using var reader = new StreamReader(AgentStorage.OpenForReading(Path.Join(this.GetDirectory(key), material.Id + TEXT_EXTENSION)), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false);
            if (!await TrySkipAsync(reader, bufferStart, token))
                return null;

            var length = await reader.ReadBlockAsync(buffer, token);
            var start = nominalStart - bufferStart;
            var end = start + PAGE_SIZE;
            var hasMore = length > end;
            if (!hasMore)
                end = length;
            else if (char.IsHighSurrogate(buffer[end - 1]))
                end--;

            if (start > 0 && length > 0 && char.IsHighSurrogate(buffer[0]))
                start = 0;

            // Somebody shortened the file:
            if (start > end || (start == end && pageNumber > 1))
                return null;

            var passages = await this.ReadPassagesAsync(key, material, bufferStart + start, bufferStart + end, token);
            return new(pageNumber, new(buffer, start, end - start), hasMore, passages);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "The text of the material '{MaterialId}' of the agent session '{SessionId}' cannot be read.", material.Id, key.SessionId);
            return null;
        }
    }

    private static async Task<bool> TrySkipAsync(StreamReader reader, int characterCount, CancellationToken token)
    {
        var buffer = new char[Math.Min(characterCount, PAGE_SIZE)];
        while (characterCount > 0)
        {
            var numRead = await reader.ReadBlockAsync(buffer.AsMemory(0, Math.Min(characterCount, buffer.Length)), token);
            if (numRead is 0)
                return false;

            characterCount -= numRead;
        }

        return true;
    }

    /// <summary>
    /// Finds out where the passages are in a text.
    /// </summary>
    /// <remarks>
    /// Most tools return JSON, in which the text of a passage stands escaped. The encoder is the one of ToolExecutionResult.
    /// </remarks>
    private static List<AgentMaterialPassage> Locate(IReadOnlyList<SourcePassage> passages, string text)
    {
        List<AgentMaterialPassage> located = new(passages.Count);
        foreach (var passage in passages)
        {
            var wanted = passage.Text;
            var start = wanted.Length is 0 ? -1 : text.IndexOf(wanted, StringComparison.Ordinal);
            if (start < 0 && wanted.Length > 0)
            {
                wanted = JavaScriptEncoder.UnsafeRelaxedJsonEscaping.Encode(wanted);
                start = text.IndexOf(wanted, StringComparison.Ordinal);
            }

            located.Add(start < 0 ? new() { Passage = passage } : new() { Start = start, End = start + wanted.Length, Passage = passage });
        }

        return located;
    }

    private async Task<IReadOnlyList<SourcePassage>> ReadPassagesAsync(AgentSessionKey key, AgentMaterial material, int start, int end, CancellationToken token)
    {
        if (material.PassageCount is 0)
            return [];

        try
        {
            var passages = await AgentStorage.ReadJsonAsync<List<AgentMaterialPassage>>(Path.Join(this.GetDirectory(key), material.Id + PASSAGES_EXTENSION), token) ?? [];
            return [..passages.Where(passage => passage.IsWithin(start, end)).Select(passage => passage.Passage)];
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            // The passages only show the user what an answer rests on, so the text is still worth reading:
            logger.LogWarning(exception, "The passages of the material '{MaterialId}' of the agent session '{SessionId}' cannot be read.", material.Id, key.SessionId);
            return [];
        }
    }

    private async Task<AgentMaterial?> TryLoadAsync(AgentSessionKey key, int number, CancellationToken token)
    {
        var id = AgentMaterialId.Of(number);
        try
        {
            var path = Path.Join(this.GetDirectory(key), id + METADATA_EXTENSION);
            if (!File.Exists(path) || await AgentStorage.ReadJsonAsync<AgentMaterial>(path, token) is not { } material)
                return null;

            material.Id = id;
            return material;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            // Nobody knows what it demands then, so nobody gets it:
            logger.LogWarning(exception, "The material '{MaterialId}' of the agent session '{SessionId}' cannot be read.", id, key.SessionId);
            return null;
        }
    }

    private string GetDirectory(AgentSessionKey key) => Path.Join(storage.GetSessionDirectory(key), DIRECTORY_NAME);

    private static int FindLastNumber(string directory) => EnumerateNumbers(directory).DefaultIfEmpty(0).Max();

    /// <summary>
    /// Goes through the numbers of the materials, also of one which a crash left incomplete, each of them once.
    /// </summary>
    private static IEnumerable<int> EnumerateNumbers(string directory)
    {
        HashSet<int> numbers = [];
        foreach (var path in Directory.EnumerateFiles(directory))
        {
            var fileName = Path.GetFileName(path.AsSpan());
            var nameLength = fileName.IndexOf('.');
            if (nameLength > 0 && AgentMaterialId.TryGetNumber(fileName[..nameLength], out var number))
                numbers.Add(number);
        }

        return numbers;
    }
}