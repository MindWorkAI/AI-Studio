using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Build.Tools;

namespace Build.Commands;

/// <summary>
/// Collects the files of a release, from GitHub or from a folder, and checks that the mirrors can serve them.
/// </summary>
/// <remarks>
/// Both ways end in the same checks, so a release from a folder, e.g., in an emergency without GitHub, meets the same
/// bar as one from GitHub. The checks cover what the updater of AI Studio relies on: latest.json names a version and
/// all platforms, each platform points to a file of the release, its signature is the one of the .sig file next to
/// that file, and the signature names the version of the release. The command does not verify the signatures
/// themselves; the updater checks every download against the public key of AI Studio.
/// </remarks>
public static partial class ReleaseCollector
{
    private const string LATEST_RELEASE_URL = "https://api.github.com/repos/MindWorkAI/AI-Studio/releases/latest";
    private const string SHA256_DIGEST_PREFIX = "sha256:";
    private const string SIGNATURE_EXTENSION = ".sig";
    private const string PARTIAL_EXTENSION = ".part";
    private const int MAX_DOWNLOAD_ATTEMPTS = 3;

    private static readonly TimeSpan TRANSFER_TIMEOUT = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan RETRY_DELAY = TimeSpan.FromSeconds(5);

    //
    // The names of the files become parts of download addresses on both mirrors, and GitLab accepts only these
    // characters in the names of package files. GitHub writes the names this way, with dots in place of spaces:
    //
    [GeneratedRegex("^[A-Za-z0-9._+-]+$")]
    private static partial Regex FileNameRegex();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Regex();

    /// <summary>
    /// The folder which keeps the downloads from GitHub between runs, one subfolder per release.
    /// </summary>
    public static string DownloadDirectory => Path.Join(Path.GetTempPath(), "mindwork-ai-studio-mirror");

    /// <summary>
    /// Downloads the latest promoted release from GitHub and checks it.
    /// </summary>
    /// <remarks>
    /// The pipeline publishes every release as a pre-release, and the maintainer promotes it once it is tested.
    /// GitHub answers "latest" with exactly that release. A file which an earlier run already downloaded, and whose
    /// size and SHA-256 match what GitHub announces, is not downloaded again, so a second run after a failed upload
    /// starts at once.
    /// </remarks>
    /// <returns>The release, or null when it cannot be downloaded or fails a check; the command has said why.</returns>
    public static async Task<MirroredRelease?> FromGitHubAsync()
    {
        Console.WriteLine("- Asking GitHub for the latest promoted release ...");
        var gitHubRelease = await ReadLatestReleaseAsync();
        if (gitHubRelease is null)
            return null;

        var version = AppVersion.FromTag(gitHubRelease.Tag);
        if (version is null)
        {
            Console.WriteLine($"- Error: The latest release on GitHub has the tag '{gitHubRelease.Tag}', which is not the tag of a version like v26.11.1.");
            return null;
        }

        //
        // The names become paths on this computer, so they are checked before anything is written:
        //
        var problems = new List<string>();
        foreach (var asset in gitHubRelease.Assets)
        {
            if (!IsServableName(asset.Name))
                problems.Add($"The file '{asset.Name}' has a name which the mirrors cannot serve.");
            else if (!Sha256Regex().IsMatch(asset.Sha256))
                problems.Add($"GitHub announces no SHA-256 for '{asset.Name}', so its download cannot be checked.");
        }

        if (problems.Count > 0)
            return ReportProblems(problems);

        var directory = Path.Join(DownloadDirectory, version.Tag);
        RemoveDownloadsOfOtherReleases(version.Tag);
        Directory.CreateDirectory(directory);

        Console.WriteLine($"- GitHub's latest promoted release is {version.Tag}, with {gitHubRelease.Assets.Count} files and {ByteSizes.Describe(gitHubRelease.Assets.Sum(asset => asset.Size))}. Downloading them into '{directory}' ...");
        var files = new List<ReleaseFile>();
        foreach (var asset in gitHubRelease.Assets.OrderBy(asset => asset.Name, StringComparer.Ordinal))
        {
            var file = await DownloadAsync(asset, directory);
            if (file is null)
            {
                Console.WriteLine($"- The downloads so far stay in '{directory}' for the next run.");
                return null;
            }

            files.Add(file);
        }

        return await CheckAsync(directory, files, version, true);
    }

    /// <summary>
    /// Reads a release from a folder and checks it.
    /// </summary>
    /// <remarks>
    /// This is the way in an emergency, when GitHub does not serve the release. The folder holds the files as the
    /// release page on GitHub names them, latest.json included. Hidden files, such as .DS_Store, stay out.
    /// </remarks>
    /// <param name="folder">The folder as the user gave it; a leading ~ stands for the home folder.</param>
    /// <returns>The release, or null when the folder fails a check; the command has said why.</returns>
    public static async Task<MirroredRelease?> FromFolderAsync(string folder)
    {
        var directory = Path.GetFullPath(Environment.ExpandHomeDirectory(folder));
        if (!Directory.Exists(directory))
        {
            Console.WriteLine($"- Error: The folder '{directory}' does not exist.");
            return null;
        }

        Console.WriteLine($"- Reading the release from '{directory}' ...");
        var files = new List<ReleaseFile>();
        foreach (var path in Directory.EnumerateFiles(directory).Where(path => !Path.GetFileName(path).StartsWith('.')).Order(StringComparer.Ordinal))
            files.Add(new(Path.GetFileName(path), path, new FileInfo(path).Length, await FileHashes.ComputeSha256Async(path)));

        return await CheckAsync(directory, files, null, false);
    }

    /// <summary>
    /// Removes the downloads of a release from GitHub, once both mirrors serve it.
    /// </summary>
    /// <remarks>
    /// A release from a folder of the user stays where it is.
    /// </remarks>
    /// <param name="release">The release whose downloads are no longer needed.</param>
    public static void RemoveDownloads(MirroredRelease release)
    {
        if (!release.IsDownloaded || !Directory.Exists(release.Directory))
            return;

        Directory.Delete(release.Directory, true);
        if (Directory.Exists(DownloadDirectory) && !Directory.EnumerateFileSystemEntries(DownloadDirectory).Any())
            Directory.Delete(DownloadDirectory);
    }

    /// <summary>
    /// Checks a release and turns it into what the mirrors receive.
    /// </summary>
    /// <remarks>
    /// Every check runs, so that one run names everything which is wrong with a release.
    /// </remarks>
    /// <param name="directory">The folder which holds the files.</param>
    /// <param name="files">All files of the release, latest.json included.</param>
    /// <param name="expectedVersion">The version GitHub names for the release, or null for a release from a folder.</param>
    /// <param name="isDownloaded">True, when the command downloaded the files into a folder of its own.</param>
    /// <returns>The release, or null when it fails a check; the command has said why.</returns>
    private static async Task<MirroredRelease?> CheckAsync(string directory, IReadOnlyList<ReleaseFile> files, AppVersion? expectedVersion, bool isDownloaded)
    {
        Console.WriteLine("- Checking the release ...");
        var problems = new List<string>();
        foreach (var file in files.Where(file => !IsServableName(file.Name)))
            problems.Add($"The file '{file.Name}' has a name which the mirrors cannot serve. Name the files as the release page on GitHub does, e.g., MindWork.AI.Studio_x64-setup.nsis.zip.");

        var manifestFile = files.FirstOrDefault(file => file.Name == UpdateManifest.FILE_NAME);
        if (manifestFile is null)
        {
            problems.Add($"The release has no {UpdateManifest.FILE_NAME}.");
            return ReportProblems(problems);
        }

        JsonNode? manifestNode;
        try
        {
            await using var stream = File.OpenRead(manifestFile.Path);
            manifestNode = await JsonNode.ParseAsync(stream);
        }
        catch (JsonException exception)
        {
            problems.Add($"{UpdateManifest.FILE_NAME} is not valid JSON: {exception.Message}");
            return ReportProblems(problems);
        }

        if (manifestNode is not JsonObject manifest)
        {
            problems.Add($"{UpdateManifest.FILE_NAME} holds no JSON object.");
            return ReportProblems(problems);
        }

        var versionText = UpdateManifest.ReadVersion(manifest);
        if (versionText is null)
        {
            problems.Add($"{UpdateManifest.FILE_NAME} names no version.");
            return ReportProblems(problems);
        }

        var version = AppVersion.FromTag(versionText);
        if (version is null)
        {
            problems.Add($"{UpdateManifest.FILE_NAME} names the version '{versionText}', which is not a version like v26.11.1.");
            return ReportProblems(problems);
        }

        if (expectedVersion is not null && version.CompareTo(expectedVersion) is not 0)
            problems.Add($"{UpdateManifest.FILE_NAME} names the version {version.Tag}, but the release on GitHub is {expectedVersion.Tag}.");

        var platforms = UpdateManifest.ReadPlatforms(manifest);
        if (platforms is null)
        {
            problems.Add($"{UpdateManifest.FILE_NAME} has no platforms.");
            return ReportProblems(problems);
        }

        foreach (var missingPlatform in UpdateManifest.PLATFORMS.Where(name => platforms.All(platform => platform.Name != name)))
            problems.Add($"{UpdateManifest.FILE_NAME} lacks the platform {missingPlatform}.");

        var filesByName = files.ToDictionary(file => file.Name, StringComparer.Ordinal);
        foreach (var platform in platforms)
            problems.AddRange(await CheckPlatformAsync(platform, version, filesByName));

        if (problems.Count > 0)
            return ReportProblems(problems);

        var releaseFiles = files.Where(file => file != manifestFile).ToList();
        var release = new MirroredRelease(version, directory, releaseFiles, manifest, isDownloaded);
        Console.WriteLine($"- {version.Tag} is complete: {releaseFiles.Count} files and {UpdateManifest.FILE_NAME}, {ByteSizes.Describe(release.TotalSize)}. The signatures of all {platforms.Count} platforms name version {version.VersionText}.");
        return release;
    }

    /// <summary>
    /// Checks the entry of one platform against the files of the release.
    /// </summary>
    /// <param name="platform">The entry of the platform in latest.json.</param>
    /// <param name="version">The version which latest.json names.</param>
    /// <param name="filesByName">The files of the release by their names.</param>
    /// <returns>What is wrong with the entry, or nothing.</returns>
    private static async Task<IReadOnlyList<string>> CheckPlatformAsync(UpdatePlatform platform, AppVersion version, Dictionary<string, ReleaseFile> filesByName)
    {
        if (platform.Url is null || platform.Signature is null)
            return [$"The platform {platform.Name} lacks its url or its signature."];

        var fileName = UpdateManifest.ReadFileName(platform.Url);
        if (!filesByName.ContainsKey(fileName))
            return [$"The platform {platform.Name} points to '{fileName}', which is not a file of the release."];

        if (!filesByName.TryGetValue($"{fileName}{SIGNATURE_EXTENSION}", out var signatureFile))
            return [$"The platform {platform.Name} points to '{fileName}', which has no '{fileName}{SIGNATURE_EXTENSION}' next to it."];

        var problems = new List<string>();
        var signatureOfFile = await File.ReadAllTextAsync(signatureFile.Path, Encoding.UTF8);
        if (signatureOfFile.Trim() != platform.Signature.Trim())
            problems.Add($"The signature of the platform {platform.Name} differs from the one in '{signatureFile.Name}'.");

        var signedVersion = UpdateManifest.ReadSignedVersion(platform.Signature);
        if (signedVersion is null)
            problems.Add($"The signature of the platform {platform.Name} names no version, so AI Studio would reject the update.");
        else if (signedVersion != version.VersionText)
            problems.Add($"The signature of the platform {platform.Name} names version {signedVersion} instead of {version.VersionText}, so AI Studio would reject the update.");

        return problems;
    }

    private static MirroredRelease? ReportProblems(IReadOnlyList<string> problems)
    {
        Console.WriteLine("- Error: The release cannot be mirrored:");
        foreach (var problem in problems)
            Console.WriteLine($"   - {problem}");

        return null;
    }

    /// <summary>
    /// Whether both mirrors can serve a file of this name, and whether it is safe as the name of a local file.
    /// </summary>
    /// <remarks>
    /// A leading dot rules out names such as .. as well as hidden files.
    /// </remarks>
    private static bool IsServableName(string name) => FileNameRegex().IsMatch(name) && !name.StartsWith('.');

    private static void RemoveDownloadsOfOtherReleases(string tag)
    {
        if (!Directory.Exists(DownloadDirectory))
            return;

        foreach (var directory in Directory.EnumerateDirectories(DownloadDirectory).Where(directory => Path.GetFileName(directory) != tag))
        {
            Console.WriteLine($"- Removing the downloads of {Path.GetFileName(directory)} from an earlier run ...");
            Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Downloads one file of the release, with up to three attempts, unless an earlier run left it complete.
    /// </summary>
    /// <param name="asset">The file as GitHub announces it.</param>
    /// <param name="directory">The folder of the release.</param>
    /// <returns>The file, or null when no attempt succeeded; the command has said why.</returns>
    private static async Task<ReleaseFile?> DownloadAsync(GitHubAsset asset, string directory)
    {
        var path = Path.Join(directory, asset.Name);
        Console.Write($"   - {asset.Name} ({ByteSizes.Describe(asset.Size)}) ...");
        if (File.Exists(path) && new FileInfo(path).Length == asset.Size && await FileHashes.ComputeSha256Async(path) == asset.Sha256)
        {
            Console.WriteLine(" already downloaded.");
            return new(asset.Name, path, asset.Size, asset.Sha256);
        }

        for (var attempt = 1; attempt <= MAX_DOWNLOAD_ATTEMPTS; attempt++)
        {
            try
            {
                await DownloadOnceAsync(asset, path);
                Console.WriteLine(" done.");
                return new(asset.Name, path, asset.Size, asset.Sha256);
            }
            catch (Exception exception) when (TransferFailures.IsTransient(exception))
            {
                Console.Write($" failed: {TransferFailures.Describe(exception)}");
                if (attempt < MAX_DOWNLOAD_ATTEMPTS)
                {
                    Console.Write($" Retrying in {RETRY_DELAY.TotalSeconds:0} seconds ...");
                    await Task.Delay(RETRY_DELAY);
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine($"- Error: Could not download '{asset.Name}' from {asset.DownloadUrl} in {MAX_DOWNLOAD_ATTEMPTS} attempts.");
        return null;
    }

    /// <summary>
    /// Downloads one file once and puts it in place, after its size and SHA-256 matched what GitHub announces.
    /// </summary>
    /// <remarks>
    /// The file goes to a partial file first, so a file of the final name is always complete. A file which arrived
    /// short or damaged is worth another attempt, like a broken connection, and leaves as an exception which
    /// TransferFailures.IsTransient recognizes.
    /// </remarks>
    private static async Task DownloadOnceAsync(GitHubAsset asset, string path)
    {
        var partialPath = $"{path}{PARTIAL_EXTENSION}";
        var receivedResponse = false;
        using var attemptTimeout = new CancellationTokenSource(MirrorHttp.RESPONSE_TIMEOUT);
        try
        {
            using var response = await MirrorHttp.CLIENT.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, attemptTimeout.Token);
            receivedResponse = true;
            response.EnsureSuccessStatusCode();

            attemptTimeout.CancelAfter(TRANSFER_TIMEOUT);
            await using (var download = await response.Content.ReadAsStreamAsync(attemptTimeout.Token))
            await using (var file = File.Create(partialPath))
                await download.CopyToAsync(file, attemptTimeout.Token);

            var size = new FileInfo(partialPath).Length;
            if (size != asset.Size)
                throw new InvalidDataException($"The file has {size} bytes instead of the {asset.Size} which GitHub announces.");

            var sha256 = await FileHashes.ComputeSha256Async(partialPath);
            if (sha256 != asset.Sha256)
                throw new InvalidDataException($"The file has the SHA-256 {sha256} instead of the {asset.Sha256} which GitHub announces.");

            File.Move(partialPath, path, true);
        }
        catch (OperationCanceledException) when (attemptTimeout.IsCancellationRequested)
        {
            throw new TimeoutException(receivedResponse
                ? $"The download did not finish within {TRANSFER_TIMEOUT.TotalMinutes:0} minutes."
                : $"There was no answer within {MirrorHttp.RESPONSE_TIMEOUT.TotalSeconds:0} seconds.");
        }
        catch (OperationCanceledException exception) when (exception.GetBaseException() is TimeoutException)
        {
            // The handler reports its connect timeout without the time it waited:
            throw new TimeoutException($"No connection could be established within {MirrorHttp.CONNECT_TIMEOUT.TotalSeconds:0} seconds.");
        }
        finally
        {
            if (File.Exists(partialPath))
                File.Delete(partialPath);
        }
    }

    /// <summary>
    /// Asks GitHub for its latest promoted release.
    /// </summary>
    /// <returns>The release, or null when GitHub does not answer or names a draft or a pre-release; the command has said why.</returns>
    private static async Task<GitHubRelease?> ReadLatestReleaseAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(MirrorHttp.RESPONSE_TIMEOUT);
            using var request = new HttpRequestMessage(HttpMethod.Get, LATEST_RELEASE_URL);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");

            using var response = await MirrorHttp.CLIENT.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine($"- Error: GitHub did not name its latest release: {(int)response.StatusCode} {response.ReasonPhrase}. Without GitHub, pass the files of the release with --from <folder>.");
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
            var root = json.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? string.Empty;
            if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean())
            {
                Console.WriteLine($"- Error: GitHub names {tag} as its latest release, but it is still a draft or a pre-release.");
                return null;
            }

            var assets = root.GetProperty("assets").EnumerateArray().Select(asset => new GitHubAsset(asset.GetProperty("name").GetString() ?? string.Empty, asset.GetProperty("size").GetInt64(), ReadSha256(asset), asset.GetProperty("browser_download_url").GetString() ?? string.Empty)).ToList();
            return new(tag, assets);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Console.WriteLine($"- Error: GitHub did not name its latest release: {TransferFailures.Describe(exception)} Without GitHub, pass the files of the release with --from <folder>.");
            return null;
        }
    }

    /// <summary>
    /// Reads the SHA-256 which GitHub announces for a file, e.g., "sha256:7be39f2d…".
    /// </summary>
    /// <returns>The hash in lowercase hexadecimal digits, or an empty text when GitHub announces none.</returns>
    private static string ReadSha256(JsonElement asset)
    {
        if (!asset.TryGetProperty("digest", out var digest) || digest.ValueKind is not JsonValueKind.String)
            return string.Empty;

        var text = digest.GetString() ?? string.Empty;
        return text.StartsWith(SHA256_DIGEST_PREFIX, StringComparison.Ordinal) ? text[SHA256_DIGEST_PREFIX.Length..].ToLowerInvariant() : string.Empty;
    }

    /// <summary>
    /// A release as GitHub announces it.
    /// </summary>
    /// <param name="Tag">The tag of the release, e.g., v26.11.1.</param>
    /// <param name="Assets">The files of the release.</param>
    private sealed record GitHubRelease(string Tag, IReadOnlyList<GitHubAsset> Assets);

    /// <summary>
    /// A file of a release as GitHub announces it.
    /// </summary>
    /// <param name="Name">The name of the file, with dots in place of spaces.</param>
    /// <param name="Size">The size in bytes.</param>
    /// <param name="Sha256">The SHA-256 in lowercase hexadecimal digits, or an empty text when GitHub announces none.</param>
    /// <param name="DownloadUrl">Where to download the file.</param>
    private sealed record GitHubAsset(string Name, long Size, string Sha256, string DownloadUrl);
}