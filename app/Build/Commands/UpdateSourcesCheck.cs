using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

using Build.Tools;

namespace Build.Commands;

/// <summary>
/// Asks every update source the way AI Studio does, once the mirrors have the release.
/// </summary>
/// <remarks>
/// The addresses come from runtime/tauri.conf.json, so the check covers what AI Studio actually asks, redirects
/// included, and not what the command believes it uploaded. For each mirror, the version, the signature of each
/// platform, and each download have to match the release. GitHub is asked as well, but only for a note: a run with
/// --from may mirror another release than GitHub announces.
/// </remarks>
public static class UpdateSourcesCheck
{
    private const string GITHUB_HOST = "github.com";

    //
    // AI Studio fills in its own platform and version. Version 0.0.0 makes every release an update, and the route
    // of our server answers alike for every platform:
    //
    private const string TARGET = "darwin";
    private const string ARCH = "aarch64";
    private const string CURRENT_VERSION = "0.0.0";

    /// <summary>
    /// Asks every update source and compares its answer with the release.
    /// </summary>
    /// <param name="release">The release which the mirrors should serve now.</param>
    /// <returns>The hosts of the mirrors whose answers match the release; the command has said what is wrong with the others.</returns>
    public static async Task<IReadOnlySet<string>> CheckAsync(MirroredRelease release)
    {
        Console.WriteLine("==============================");
        Console.WriteLine("- Asking every update source the way AI Studio does ...");

        var passedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var endpoints = await ReadEndpointsAsync();
        foreach (var endpoint in endpoints)
        {
            var address = endpoint.Replace("{{target}}", TARGET).Replace("{{arch}}", ARCH).Replace("{{current_version}}", CURRENT_VERSION);
            var host = Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri.Host : address;
            var problems = await CheckSourceAsync(address, host, release);
            if (problems is null)
                continue;

            if (problems.Count is 0)
            {
                Console.WriteLine($"- {host} announces {release.Version.Tag}, with the same signatures for all {UpdateManifest.PLATFORMS.Count} platforms, and all its downloads answer.");
                passedHosts.Add(host);
                continue;
            }

            Console.WriteLine($"- Error: {host} does not serve {release.Version.Tag} as it should:");
            foreach (var problem in problems)
                Console.WriteLine($"   - {problem}");
        }

        foreach (var missingHost in new[] { UpdatesServerMirror.HOST, GitLabMirror.HOST }.Where(mirrorHost => endpoints.All(endpoint => !endpoint.Contains($"://{mirrorHost}/", StringComparison.OrdinalIgnoreCase))))
            Console.WriteLine($"- Error: The update addresses in runtime/tauri.conf.json lack {missingHost}, so AI Studio never asks it.");

        return passedHosts;
    }

    /// <summary>
    /// Asks one update source and compares its answer with the release.
    /// </summary>
    /// <param name="address">The update address, with platform and version filled in.</param>
    /// <param name="host">The host of the address.</param>
    /// <param name="release">The release which the source should serve.</param>
    /// <returns>What is wrong with the answer of a mirror, or nothing; null for GitHub, whose answer only gets a note.</returns>
    private static async Task<IReadOnlyList<string>?> CheckSourceAsync(string address, string host, MirroredRelease release)
    {
        var isGitHub = host.Equals(GITHUB_HOST, StringComparison.OrdinalIgnoreCase);
        var answer = await ReadManifestAsync(address);
        if (answer.Manifest is not { } manifest)
        {
            if (!isGitHub)
                return [answer.Problem];

            Console.WriteLine($"- Note: {answer.Problem}");
            return null;
        }

        var version = UpdateManifest.ReadVersion(manifest);
        if (isGitHub)
        {
            Console.WriteLine(version == release.Version.Tag
                ? $"- {host} announces {version}, too."
                : $"- Note: {host} announces {version ?? "no version"}, while the mirrors now serve {release.Version.Tag}.");

            return null;
        }

        var problems = new List<string>();
        if (version != release.Version.Tag)
            problems.Add($"It announces {version ?? "no version"} instead of {release.Version.Tag}.");

        var platforms = UpdateManifest.ReadPlatforms(manifest) ?? [];
        foreach (var expectedPlatform in UpdateManifest.ReadPlatforms(release.Manifest) ?? [])
        {
            var platform = platforms.FirstOrDefault(candidate => candidate.Name == expectedPlatform.Name);
            if (platform?.Url is null)
            {
                problems.Add($"It lacks the platform {expectedPlatform.Name}.");
                continue;
            }

            if (platform.Signature != expectedPlatform.Signature)
                problems.Add($"The signature of the platform {platform.Name} differs from the one of the release.");

            if (!Uri.TryCreate(platform.Url, UriKind.Absolute, out var url) || !url.Host.Equals(host, StringComparison.OrdinalIgnoreCase))
                problems.Add($"The platform {platform.Name} points to {platform.Url}, which is not a download of {host}.");
            else if (await ProbeDownloadAsync(platform.Url) is { } downloadProblem)
                problems.Add($"The download of the platform {platform.Name} fails: {downloadProblem}");
        }

        return problems;
    }

    /// <summary>
    /// Reads the update addresses which AI Studio asks, in their order.
    /// </summary>
    private static async Task<IReadOnlyList<string>> ReadEndpointsAsync()
    {
        var path = Path.Join(Environment.GetRustRuntimeDirectory(), "tauri.conf.json");
        await using var stream = File.OpenRead(path);
        var configuration = await JsonNode.ParseAsync(stream, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (configuration?["plugins"]?["updater"]?["endpoints"] is not JsonArray endpoints)
        {
            Console.WriteLine($"- Error: '{path}' lists no update addresses in plugins.updater.endpoints.");
            return [];
        }

        return [.. endpoints.Select(endpoint => endpoint is JsonValue value && value.TryGetValue(out string? text) ? text : null).OfType<string>()];
    }

    /// <summary>
    /// Downloads the latest.json which an update address answers with, following redirects as AI Studio does.
    /// </summary>
    /// <returns>The manifest, or why the address sent none.</returns>
    private static async Task<ManifestAnswer> ReadManifestAsync(string address)
    {
        try
        {
            using var timeout = new CancellationTokenSource(MirrorHttp.RESPONSE_TIMEOUT);
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.Accept.ParseAdd("application/json");

            using var response = await MirrorHttp.CLIENT.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
                return new(null, $"{address} answered with {(int)response.StatusCode} {response.ReasonPhrase}.");

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            return await JsonNode.ParseAsync(stream, cancellationToken: timeout.Token) is JsonObject manifest
                ? new(manifest, string.Empty)
                : new(null, $"{address} answered with JSON, but not with a latest.json.");
        }
        catch (JsonException)
        {
            return new(null, $"{address} answered with something other than JSON.");
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            return new(null, $"{address} did not answer: {TransferFailures.Describe(exception)}");
        }
    }

    /// <summary>
    /// Checks that a download address answers, without downloading the file.
    /// </summary>
    /// <remarks>
    /// The request asks for the first byte only. A server which ignores the range sends the whole file instead, so the
    /// command reads only the headers and closes the connection right after.
    /// </remarks>
    /// <returns>What went wrong, or null when the download answers.</returns>
    private static async Task<string?> ProbeDownloadAsync(string address)
    {
        try
        {
            using var timeout = new CancellationTokenSource(MirrorHttp.RESPONSE_TIMEOUT);
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.Range = new(0, 0);

            using var response = await MirrorHttp.CLIENT.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            return response.StatusCode is HttpStatusCode.OK or HttpStatusCode.PartialContent ? null : $"{address} answered with {(int)response.StatusCode} {response.ReasonPhrase}.";
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            return $"{address} did not answer: {TransferFailures.Describe(exception)}";
        }
    }

    /// <summary>
    /// What an update address answered with.
    /// </summary>
    /// <param name="Manifest">The latest.json, or null when the address sent none.</param>
    /// <param name="Problem">Why the address sent no latest.json, or an empty text when it sent one.</param>
    private sealed record ManifestAnswer(JsonObject? Manifest, string Problem);
}