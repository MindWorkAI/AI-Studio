using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Build.Tools;

namespace Build.Commands;

/// <summary>
/// Mirrors a release to our own update server, updates.mindworkai.org.
/// </summary>
/// <remarks>
/// Caddy on the server serves the folder /srv/updates: its latest.json answers the route /api/v1/updates/stable/*,
/// and the files of each release lie below releases/&lt;tag&gt;/. The command reaches the folder by rsync over SSH, as
/// the user updates-upload, whom rrsync confines to that folder; "Mirroring a release" in app/Build/AGENTS.md
/// describes the setup. The files of the release go first and latest.json last, so that the server never announces
/// a version whose files are not complete.
/// </remarks>
public static partial class UpdatesServerMirror
{
    /// <summary>
    /// The name of the mirror in the output of the command.
    /// </summary>
    public const string NAME = HOST;

    /// <summary>
    /// The host of the mirror, in its update address and in its download addresses.
    /// </summary>
    public const string HOST = "updates.mindworkai.org";

    private const string SSH_HOST = "mindwork-updates";
    private const string BASE_URL = $"https://{HOST}";
    private const string MANIFEST_URL = $"{BASE_URL}/{UpdateManifest.FILE_NAME}";
    private const string RELEASES_FOLDER = "releases";
    private const int RELEASES_TO_KEEP = 10;

    [GeneratedRegex(@"^rsync\s+version\s+v?(\d+)\.")]
    private static partial Regex RsyncVersionRegex();

    /// <summary>
    /// Where the server serves a file of a release.
    /// </summary>
    /// <param name="version">The version of the release.</param>
    /// <param name="fileName">The name of the file.</param>
    /// <returns>The download address of the file.</returns>
    public static string GetDownloadAddress(AppVersion version, string fileName) => $"{BASE_URL}/{RELEASES_FOLDER}/{version.Tag}/{Uri.EscapeDataString(fileName)}";

    /// <summary>
    /// Checks that rsync 3 is installed, before the command downloads anything.
    /// </summary>
    /// <remarks>
    /// macOS brings openrsync instead, which rrsync on the server refuses, and which does not understand the octal
    /// form of --chmod either.
    /// </remarks>
    /// <returns>True, when rsync 3 or newer comes first on the PATH; otherwise, the command has said what to do.</returns>
    public static async Task<bool> IsRsyncReadyAsync()
    {
        var output = await CommandRunner.ReadOutputAsync(Directory.GetCurrentDirectory(), "rsync", ["--version"]);
        if (output.ExitCode is CommandRunner.COULD_NOT_START)
            return false;

        var match = RsyncVersionRegex().Match(output.Text);
        if (output.ExitCode is 0 && match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major) && major >= 3)
            return true;

        Console.WriteLine($"- Error: The command needs rsync 3 for {NAME}, but 'rsync --version' names another one. macOS brings openrsync, which the server refuses. Install rsync 3, e.g., with 'brew install rsync', and make sure that it comes first on the PATH.");
        return false;
    }

    /// <summary>
    /// Mirrors a release to the server, unless the server already announces a newer version.
    /// </summary>
    /// <param name="release">The checked release.</param>
    /// <param name="dryRun">True, when the command only shows what it would upload and remove.</param>
    /// <returns>How mirroring ended; after a failure, the command has said why.</returns>
    public static async Task<MirrorOutcome> MirrorAsync(MirroredRelease release, bool dryRun)
    {
        Console.WriteLine("==============================");
        Console.WriteLine($"- {(dryRun ? "Dry run for" : "Mirroring")} {release.Version.Tag} to {NAME} ...");

        var serverReleases = await ListReleasesAsync();
        if (serverReleases is null)
            return MirrorOutcome.FAILED;

        var announced = await ReadAnnouncedVersionAsync();
        if (announced is null)
            return MirrorOutcome.FAILED;

        Console.WriteLine($"- {NAME} announces {announced.Description} and keeps {serverReleases.Count(name => AppVersion.FromTag(name) is not null)} releases.");
        if (announced.IsNewerThan(release.Version))
        {
            Console.WriteLine($"- {NAME} already announces {announced.Description}, which is newer than {release.Version.Tag}. The command leaves it as it is.");
            return MirrorOutcome.SKIPPED_NEWER;
        }

        if (!await UploadFilesAsync(release, dryRun))
            return MirrorOutcome.FAILED;

        if (!await AnnounceAsync(release, dryRun))
            return MirrorOutcome.FAILED;

        if (!await RemoveOldReleasesAsync(serverReleases, release.Version, dryRun))
            return MirrorOutcome.FAILED;

        return dryRun ? MirrorOutcome.DRY_RUN : MirrorOutcome.DONE;
    }

    /// <summary>
    /// Lists the folders below releases/ on the server, which also checks the access.
    /// </summary>
    /// <returns>The folders, or null when the server cannot be reached; the command has said why.</returns>
    private static async Task<IReadOnlyList<string>?> ListReleasesAsync()
    {
        Console.WriteLine($"- Asking {NAME} for its releases ...");
        var output = await CommandRunner.ReadOutputAsync(Directory.GetCurrentDirectory(), "rsync", ["--list-only", $"{SSH_HOST}:{RELEASES_FOLDER}/"]);
        if (output.ExitCode is CommandRunner.COULD_NOT_START)
            return null;

        if (output.ExitCode is not 0)
        {
            Console.WriteLine($"- Error: rsync could not list the releases on {NAME}, exit code {output.ExitCode}. Check the SSH alias '{SSH_HOST}' and the setup in \"Mirroring a release\" in app/Build/AGENTS.md.");
            return null;
        }

        //
        // Each line names the permissions, the size, the date, the time, and the name, e.g.,
        // "drwxr-xr-x          4,096 2026/12/06 20:00:00 v26.11.1". The first line stands for the folder itself:
        //
        var folders = new List<string>();
        foreach (var line in output.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split(' ', 5, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length is 5 && fields[0].StartsWith('d') && fields[4] is not ".")
                folders.Add(fields[4]);
        }

        return folders;
    }

    /// <summary>
    /// Reads which version the server announces right now, from its latest.json.
    /// </summary>
    /// <returns>The announced version, or null when the server does not answer; the command has said why.</returns>
    private static async Task<AnnouncedVersion?> ReadAnnouncedVersionAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(MirrorHttp.RESPONSE_TIMEOUT);
            using var response = await MirrorHttp.CLIENT.GetAsync(MANIFEST_URL, timeout.Token);
            if (response.StatusCode is HttpStatusCode.NotFound)
                return new(null);

            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine($"- Error: {MANIFEST_URL} answered with {(int)response.StatusCode} {response.ReasonPhrase}.");
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            var versionText = await JsonNode.ParseAsync(stream, cancellationToken: timeout.Token) is JsonObject manifest ? UpdateManifest.ReadVersion(manifest) : null;
            var version = versionText is null ? null : AppVersion.FromTag(versionText);
            if (version is null)
                Console.WriteLine($"- Warning: {MANIFEST_URL} names no version like v26.11.1. The command replaces it.");

            return new(version);
        }
        catch (JsonException)
        {
            Console.WriteLine($"- Warning: {MANIFEST_URL} is not valid JSON. The command replaces it.");
            return new(null);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            Console.WriteLine($"- Error: {MANIFEST_URL} did not answer: {TransferFailures.Describe(exception)}");
            return null;
        }
    }

    /// <summary>
    /// Uploads the files of the release, except its latest.json, into releases/&lt;tag&gt;/ on the server.
    /// </summary>
    /// <remarks>
    /// rsync skips what is already there with the same size and time, so a second run uploads only what the first
    /// one missed. The umask of the server is 077; --chmod and the umask 022 of the forced command in authorized_keys
    /// make the files readable for Caddy all the same.
    /// </remarks>
    /// <returns>True, when the files arrived, or in a dry run, when rsync could tell what it would upload.</returns>
    private static async Task<bool> UploadFilesAsync(MirroredRelease release, bool dryRun)
    {
        Console.WriteLine(dryRun
            ? $"- rsync names the files which it would upload into {RELEASES_FOLDER}/{release.Version.Tag}/:"
            : $"- Uploading {release.Files.Count} files, {ByteSizes.Describe(release.TotalSize)}, into {RELEASES_FOLDER}/{release.Version.Tag}/; rsync skips those which are already there ...");

        List<string> arguments = ["--times", "--perms", "--chmod=D755,F644", "--verbose", "--files-from=-"];
        if (dryRun)
            arguments.Add("--dry-run");

        arguments.Add($"{release.Directory}/");
        arguments.Add($"{SSH_HOST}:{RELEASES_FOLDER}/{release.Version.Tag}/");

        var exitCode = await CommandRunner.RunAsync(Directory.GetCurrentDirectory(), "rsync", arguments, async input =>
        {
            foreach (var file in release.Files)
                await input.WriteAsync(Encoding.UTF8.GetBytes($"{file.Name}\n"));
        });

        if (exitCode is 0)
            return true;

        if (exitCode is not CommandRunner.COULD_NOT_START)
            Console.WriteLine($"- Error: rsync could not upload the files to {NAME}, exit code {exitCode}. A second run continues where this one ended.");

        return false;
    }

    /// <summary>
    /// Points latest.json of the server to the release, which makes the server announce it.
    /// </summary>
    /// <returns>True, when the server announces the release, or in a dry run.</returns>
    private static async Task<bool> AnnounceAsync(MirroredRelease release, bool dryRun)
    {
        if (dryRun)
        {
            Console.WriteLine($"- The command would then point {UpdateManifest.FILE_NAME} on {NAME} to {release.Version.Tag}.");
            return true;
        }

        Console.WriteLine($"- Pointing {UpdateManifest.FILE_NAME} on {NAME} to {release.Version.Tag} ...");
        var manifest = UpdateManifest.WithDownloadAddresses(release.Manifest, fileName => GetDownloadAddress(release.Version, fileName));
        var folder = Directory.CreateTempSubdirectory("mindwork-ai-studio-manifest-");
        try
        {
            var path = Path.Join(folder.FullName, UpdateManifest.FILE_NAME);
            await UpdateManifest.WriteAsync(manifest, path);

            //
            // rsync writes a hidden file next to the old latest.json and renames it once it is complete. So Caddy
            // serves either the old or the new manifest, never a part of one. Never add --inplace here:
            //
            var exitCode = await CommandRunner.RunAsync(Directory.GetCurrentDirectory(), "rsync", ["--perms", "--chmod=F644", path, $"{SSH_HOST}:{UpdateManifest.FILE_NAME}"]);
            if (exitCode is 0)
                return true;

            if (exitCode is not CommandRunner.COULD_NOT_START)
                Console.WriteLine($"- Error: rsync could not upload {UpdateManifest.FILE_NAME} to {NAME}, exit code {exitCode}. The server still announces the version it announced before.");

            return false;
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>
    /// Removes the releases beyond the newest ten from the server.
    /// </summary>
    /// <remarks>
    /// The release just mirrored always stays, and folders whose names are not the tag of a version stay untouched.
    /// rsync deletes exactly the folders which the filter includes, by syncing an empty folder over releases/ while
    /// it excludes everything else.
    /// </remarks>
    /// <param name="serverFolders">The folders below releases/ before the upload.</param>
    /// <param name="version">The version of the release just mirrored.</param>
    /// <param name="dryRun">True, when the command only shows what it would remove.</param>
    /// <returns>True, when the old releases are gone, or in a dry run.</returns>
    private static async Task<bool> RemoveOldReleasesAsync(IReadOnlyList<string> serverFolders, AppVersion version, bool dryRun)
    {
        var otherFolders = serverFolders.Where(name => AppVersion.FromTag(name) is null).ToList();
        if (otherFolders.Count > 0)
            Console.WriteLine($"- Leaving alone what is not a release in {RELEASES_FOLDER}/: {string.Join(", ", otherFolders)}.");

        var releases = serverFolders.Select(name => new ServerRelease(name, AppVersion.FromTag(name))).Where(release => release.Version is not null).ToList();
        var versionsToKeep = releases.Select(release => release.Version!).Append(version).Distinct().OrderDescending().Take(RELEASES_TO_KEEP).Append(version).ToHashSet();
        var obsolete = releases.Where(release => !versionsToKeep.Contains(release.Version!)).Select(release => release.Name).Order(StringComparer.Ordinal).ToList();
        if (obsolete.Count is 0)
        {
            Console.WriteLine($"- No release to remove: {NAME} keeps the newest {RELEASES_TO_KEEP}.");
            return true;
        }

        if (dryRun)
        {
            Console.WriteLine($"- The command would remove these releases from {NAME}: {string.Join(", ", obsolete)}.");
            return true;
        }

        Console.WriteLine($"- Removing the releases beyond the newest {RELEASES_TO_KEEP} from {NAME}: {string.Join(", ", obsolete)} ...");
        var emptyFolder = Directory.CreateTempSubdirectory("mindwork-ai-studio-empty-");
        try
        {
            List<string> arguments = ["--recursive", "--delete"];
            arguments.AddRange(obsolete.Select(name => $"--include=/{name}/***"));
            arguments.Add("--exclude=*");
            arguments.Add($"{emptyFolder.FullName}/");
            arguments.Add($"{SSH_HOST}:{RELEASES_FOLDER}/");

            var exitCode = await CommandRunner.RunAsync(Directory.GetCurrentDirectory(), "rsync", arguments);
            if (exitCode is 0)
                return true;

            if (exitCode is not CommandRunner.COULD_NOT_START)
                Console.WriteLine($"- Error: rsync could not remove the old releases from {NAME}, exit code {exitCode}. The server serves {version.Tag} all the same.");

            return false;
        }
        finally
        {
            emptyFolder.Delete(true);
        }
    }

    /// <summary>
    /// A folder below releases/ on the server.
    /// </summary>
    /// <param name="Name">The name of the folder, as the server lists it.</param>
    /// <param name="Version">The version which the name stands for, or null when it is not the tag of a version.</param>
    private sealed record ServerRelease(string Name, AppVersion? Version);
}