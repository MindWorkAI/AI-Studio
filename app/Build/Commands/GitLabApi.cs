using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

using Build.Tools;

namespace Build.Commands;

/// <summary>
/// Calls the REST API of GitLab for the project mindworkai/ai-studio, with the access token of the maintainer.
/// </summary>
/// <remarks>
/// The token travels only in the header PRIVATE-TOKEN, never in an address, and never appears in the output of the
/// command. A request which does not reach GitLab ends in an HttpRequestException or an OperationCanceledException,
/// which the caller handles.
/// </remarks>
/// <param name="token">The access token, with the scope api.</param>
public sealed class GitLabApi(string token)
{
    /// <summary>
    /// The ID of the project mindworkai/ai-studio.
    /// </summary>
    public const string PROJECT_ID = "89857024";

    private const string API_URL = $"https://{GitLabMirror.HOST}/api/v4";
    private const string TOKEN_HEADER = "PRIVATE-TOKEN";
    private const int PAGE_SIZE = 100;

    /// <summary>
    /// The address of the project in the API, the start of all its download addresses.
    /// </summary>
    public const string PROJECT_URL = $"{API_URL}/projects/{PROJECT_ID}";

    private static readonly TimeSpan UPLOAD_TIMEOUT = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Sends a request to the API and reads the answer.
    /// </summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The path below https://gitlab.com/api/v4/, with its query, e.g., personal_access_tokens/self.</param>
    /// <param name="body">The content of the request, or null for none.</param>
    /// <returns>The answer of GitLab, whatever its status.</returns>
    public async Task<GitLabAnswer> SendAsync(HttpMethod method, string path, JsonObject? body = null)
    {
        using var timeout = new CancellationTokenSource(MirrorHttp.RESPONSE_TIMEOUT);
        using var request = new HttpRequestMessage(method, $"{API_URL}/{path}");
        request.Headers.Add(TOKEN_HEADER, token);
        if (body is not null)
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await MirrorHttp.CLIENT.SendAsync(request, timeout.Token);
        return new(response.StatusCode, await ReadJsonAsync(response, timeout.Token));
    }

    /// <summary>
    /// Reads all pages of a list.
    /// </summary>
    /// <param name="path">The path of the list below https://gitlab.com/api/v4/, with its query.</param>
    /// <param name="what">What the list is for, for the message when GitLab refuses, e.g., "list the releases".</param>
    /// <returns>All entries of the list.</returns>
    public async Task<IReadOnlyList<JsonObject>> ListAsync(string path, string what)
    {
        var entries = new List<JsonObject>();
        var separator = path.Contains('?') ? '&' : '?';
        for (var page = 1; ; page++)
        {
            var answer = (await this.SendAsync(HttpMethod.Get, $"{path}{separator}per_page={PAGE_SIZE}&page={page}")).EnsureSuccess(what);
            if (answer.Json is not JsonArray pageEntries)
                throw new GitLabException($"GitLab sent no list when asked to {what}.");

            entries.AddRange(pageEntries.OfType<JsonObject>());
            if (pageEntries.Count < PAGE_SIZE)
                return entries;
        }
    }

    /// <summary>
    /// Uploads a file to the API, as a stream, with a time budget of its own.
    /// </summary>
    /// <param name="path">The path below https://gitlab.com/api/v4/, with its query.</param>
    /// <param name="filePath">The file to upload.</param>
    /// <returns>The answer of GitLab, whatever its status.</returns>
    public async Task<GitLabAnswer> UploadAsync(string path, string filePath)
    {
        await using var file = File.OpenRead(filePath);
        using var timeout = new CancellationTokenSource(UPLOAD_TIMEOUT);
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{API_URL}/{path}");
        request.Headers.Add(TOKEN_HEADER, token);
        request.Content = new StreamContent(file);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        try
        {
            using var response = await MirrorHttp.CLIENT.SendAsync(request, timeout.Token);
            return new(response.StatusCode, await ReadJsonAsync(response, timeout.Token));
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException($"The upload did not finish within {UPLOAD_TIMEOUT.TotalMinutes:0} minutes.");
        }
    }

    private static async Task<JsonNode?> ReadJsonAsync(HttpResponseMessage response, CancellationToken token)
    {
        var text = await response.Content.ReadAsStringAsync(token);
        if (string.IsNullOrWhiteSpace(text))
            return null;

        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}