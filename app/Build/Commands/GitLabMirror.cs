using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

using Build.Tools;

namespace Build.Commands;

/// <summary>
/// Mirrors a release to GitLab, the last of the update sources of AI Studio.
/// </summary>
/// <remarks>
/// The files go into the generic package ai-studio of the project mindworkai/ai-studio, one package version per
/// release, whose files everybody may download. A release of the same tag links to them, latest.json under the
/// direct asset path /latest.json, so that AI Studio finds it at
/// https://gitlab.com/mindworkai/ai-studio/-/releases/permalink/latest/downloads/latest.json. GitLab counts the
/// release with the newest release date as the latest one, so the release comes last, once all its files are there.
/// The token belongs to a service account which is maintainer of this project only; "Mirroring a release" in
/// app/Build/AGENTS.md describes the setup.
/// </remarks>
public static class GitLabMirror
{
    /// <summary>
    /// The name of the mirror in the output of the command.
    /// </summary>
    public const string NAME = "GitLab";

    /// <summary>
    /// The host of the mirror, in its update address and in its download addresses.
    /// </summary>
    public const string HOST = "gitlab.com";

    /// <summary>
    /// The environment variable which may hold the token, so that the command does not ask for it.
    /// </summary>
    public const string TOKEN_VARIABLE = "AI_STUDIO_GITLAB_TOKEN";

    private const string PROJECT_PATH = $"projects/{GitLabApi.PROJECT_ID}";
    private const string PACKAGE_NAME = "ai-studio";
    private const string REQUIRED_SCOPE = "api";
    private const int MAINTAINER_ACCESS_LEVEL = 40;
    private const int RELEASES_TO_KEEP = 3;
    private const int TOKEN_EXPIRY_WARNING_DAYS = 30;
    private const int MAX_UPLOAD_ATTEMPTS = 3;

    private static readonly TimeSpan RETRY_DELAY = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Where GitLab serves a file of a release.
    /// </summary>
    /// <param name="version">The version of the release.</param>
    /// <param name="fileName">The name of the file.</param>
    /// <returns>The download address of the file.</returns>
    public static string GetDownloadAddress(AppVersion version, string fileName) => $"{GitLabApi.PROJECT_URL}/packages/generic/{PACKAGE_NAME}/{version.Tag}/{Uri.EscapeDataString(fileName)}";

    /// <summary>
    /// Reads the token from the environment variable, or asks for it without showing what the user types.
    /// </summary>
    /// <remarks>
    /// The command asks before it downloads the release, so that nobody has to wait for the download to enter it.
    /// Without a terminal, e.g., with redirected input, it cannot ask and goes on without GitLab.
    /// </remarks>
    /// <returns>The token, or null when there is none.</returns>
    public static string? ReadToken()
    {
        var token = System.Environment.GetEnvironmentVariable(TOKEN_VARIABLE);
        if (!string.IsNullOrWhiteSpace(token))
            return token.Trim();

        if (Console.IsInputRedirected)
            return null;

        Console.Write($"- The token for {NAME}, hidden while you type; leave it empty to skip {NAME}: ");
        var input = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(true);
            if (key.Key is ConsoleKey.Enter)
                break;

            if (key.Key is ConsoleKey.Backspace)
            {
                if (input.Length > 0)
                    input.Length--;

                continue;
            }

            if (!char.IsControl(key.KeyChar))
                input.Append(key.KeyChar);
        }

        Console.WriteLine();
        var enteredToken = input.ToString().Trim();
        return enteredToken.Length is 0 ? null : enteredToken;
    }

    /// <summary>
    /// Mirrors a release to GitLab, unless GitLab already announces a newer version.
    /// </summary>
    /// <param name="release">The checked release.</param>
    /// <param name="token">The token, or null when there is none.</param>
    /// <param name="dryRun">True, when the command only shows what it would upload, create, and remove.</param>
    /// <returns>How mirroring ended; after a failure, the command has said why.</returns>
    public static async Task<MirrorOutcome> MirrorAsync(MirroredRelease release, string? token, bool dryRun)
    {
        Console.WriteLine("==============================");
        Console.WriteLine($"- {(dryRun ? "Dry run for" : "Mirroring")} {release.Version.Tag} to {NAME} ...");
        if (token is null)
        {
            Console.WriteLine($"- There is no token for {NAME}, so the command leaves it out. Set {TOKEN_VARIABLE}, or enter the token when the command asks for it.");
            return MirrorOutcome.NO_TOKEN;
        }

        try
        {
            return await MirrorAsync(new GitLabApi(token), release, dryRun);
        }
        catch (GitLabException exception)
        {
            Console.WriteLine($"- Error: {exception.Message}");
            return MirrorOutcome.FAILED;
        }
        catch (Exception exception) when (TransferFailures.IsTransient(exception))
        {
            Console.WriteLine($"- Error: {NAME} did not answer: {TransferFailures.Describe(exception)} A second run continues where this one ended.");
            return MirrorOutcome.FAILED;
        }
    }

    private static async Task<MirrorOutcome> MirrorAsync(GitLabApi api, MirroredRelease release, bool dryRun)
    {
        await CheckAccessAsync(api);
        if (!await HasTagAsync(api, release.Version))
            return MirrorOutcome.FAILED;

        var announced = await ReadAnnouncedVersionAsync(api);
        Console.WriteLine($"- {NAME} announces {announced.Description}.");
        if (announced.IsNewerThan(release.Version))
        {
            Console.WriteLine($"- {NAME} already announces {announced.Description}, which is newer than {release.Version.Tag}. The command leaves it as it is.");
            return MirrorOutcome.SKIPPED_NEWER;
        }

        var manifestFolder = Directory.CreateTempSubdirectory("mindwork-ai-studio-manifest-");
        try
        {
            //
            // The manifest of GitLab goes into the package last, after all files it points to:
            //
            var manifestPath = Path.Join(manifestFolder.FullName, UpdateManifest.FILE_NAME);
            await UpdateManifest.WriteAsync(UpdateManifest.WithDownloadAddresses(release.Manifest, fileName => GetDownloadAddress(release.Version, fileName)), manifestPath);
            var manifestFile = new ReleaseFile(UpdateManifest.FILE_NAME, manifestPath, new FileInfo(manifestPath).Length, await FileHashes.ComputeSha256Async(manifestPath));
            var files = release.Files.Append(manifestFile).ToList();

            await UploadFilesAsync(api, release.Version, files, dryRun);
            await PublishReleaseAsync(api, release, files, dryRun);
            await RemoveOldReleasesAsync(api, release.Version, dryRun);
            return dryRun ? MirrorOutcome.DRY_RUN : MirrorOutcome.DONE;
        }
        finally
        {
            manifestFolder.Delete(true);
        }
    }

    /// <summary>
    /// Checks that the token is active, has the scope api, and makes its owner maintainer of the project.
    /// </summary>
    /// <remarks>
    /// Deleting old packages needs the role maintainer. A token runs out after a year at the latest, so the command
    /// warns a month before.
    /// </remarks>
    private static async Task CheckAccessAsync(GitLabApi api)
    {
        Console.WriteLine($"- Checking the token for {NAME} ...");
        var tokenAnswer = await api.SendAsync(HttpMethod.Get, "personal_access_tokens/self");
        if (tokenAnswer.Status is HttpStatusCode.Unauthorized)
            throw new GitLabException($"{NAME} does not accept the token: it is unknown, revoked, or expired. Create a new one, see \"Mirroring a release\" in app/Build/AGENTS.md.");

        tokenAnswer.EnsureSuccess("describe the token");
        if ((tokenAnswer.Json as JsonObject)?["scopes"] is not JsonArray scopes || !scopes.Any(scope => scope is JsonValue value && value.TryGetValue(out string? name) && name == REQUIRED_SCOPE))
            throw new GitLabException($"The token for {NAME} lacks the scope {REQUIRED_SCOPE}.");

        var expiresAt = JsonFields.ReadString(tokenAnswer.Json, "expires_at");
        if (expiresAt is not null && DateOnly.TryParseExact(expiresAt, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiryDate))
        {
            var daysLeft = expiryDate.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow).DayNumber;
            Console.WriteLine(daysLeft < TOKEN_EXPIRY_WARNING_DAYS
                ? $"- Warning: The token for {NAME} runs out on {expiresAt}, in {daysLeft} days. Create a new one in time."
                : $"- The token for {NAME} is valid until {expiresAt}.");
        }

        var project = (await api.SendAsync(HttpMethod.Get, PROJECT_PATH)).EnsureSuccess("describe the project");
        var permissions = (project.Json as JsonObject)?["permissions"];
        var accessLevel = Math.Max(JsonFields.ReadInt64(permissions?["project_access"], "access_level") ?? 0, JsonFields.ReadInt64(permissions?["group_access"], "access_level") ?? 0);
        if (accessLevel < MAINTAINER_ACCESS_LEVEL)
            throw new GitLabException($"The owner of the token is not maintainer of the project on {NAME}, which the command needs to remove old packages.");
    }

    /// <summary>
    /// Checks that GitLab has the tag of the release, which a release on GitLab needs.
    /// </summary>
    /// <remarks>
    /// The tags reach GitLab through Gitea only: Gitea pulls from GitHub and pushes to GitLab, every few hours each.
    /// A tag pushed to GitLab directly would vanish with the next push of Gitea, and the release on GitLab with it.
    /// </remarks>
    /// <returns>True, when GitLab has the tag; otherwise, the command has said what to do.</returns>
    private static async Task<bool> HasTagAsync(GitLabApi api, AppVersion version)
    {
        var answer = await api.SendAsync(HttpMethod.Get, $"{PROJECT_PATH}/repository/tags/{Uri.EscapeDataString(version.Tag)}");
        if (answer.Status is HttpStatusCode.NotFound)
        {
            Console.WriteLine($"- Error: {NAME} lacks the tag {version.Tag}, which a release on {NAME} needs. The tags reach {NAME} through Gitea: in Gitea, synchronize the pull mirror of AI-Studio first, then its push mirror to {NAME}, and run the command again.");
            Console.WriteLine($"   Do not push the tag to {NAME} directly: the next push of Gitea would delete it again, and the release on {NAME} with it.");
            return false;
        }

        answer.EnsureSuccess($"look up the tag {version.Tag}");
        return true;
    }

    /// <summary>
    /// Reads which version GitLab announces right now, from its latest release.
    /// </summary>
    private static async Task<AnnouncedVersion> ReadAnnouncedVersionAsync(GitLabApi api)
    {
        var answer = await api.SendAsync(HttpMethod.Get, $"{PROJECT_PATH}/releases/permalink/latest");
        if (answer.Status is HttpStatusCode.NotFound)
            return new(null);

        answer.EnsureSuccess("name its latest release");
        var tag = JsonFields.ReadString(answer.Json, "tag_name");
        return new(tag is null ? null : AppVersion.FromTag(tag));
    }

    /// <summary>
    /// Uploads the files of the release into its package version, latest.json last.
    /// </summary>
    /// <remarks>
    /// GitLab keeps a file twice when it is uploaded twice and serves the newer one. So a file whose newest copy has the
    /// same SHA-256 stays, a file which differs is uploaded again, and the older copies of each name go away. A second
    /// run after a failed one uploads only what the first one missed.
    /// </remarks>
    private static async Task UploadFilesAsync(GitLabApi api, AppVersion version, List<ReleaseFile> files, bool dryRun)
    {
        var existingFiles = await ListPackageFilesAsync(api, version);
        var filesToUpload = files.Where(file => FindNewestCopy(existingFiles, file.Name)?.Sha256 != file.Sha256).ToList();
        if (dryRun)
        {
            Console.WriteLine(filesToUpload.Count is 0
                ? $"- The package {PACKAGE_NAME} {version.Tag} on {NAME} has all {files.Count} files already."
                : $"- The command would upload {filesToUpload.Count} of {files.Count} files, {ByteSizes.Describe(filesToUpload.Sum(file => file.Size))}, into the package {PACKAGE_NAME} {version.Tag} on {NAME}: {string.Join(", ", filesToUpload.Select(file => file.Name))}.");

            return;
        }

        Console.WriteLine($"- Uploading {filesToUpload.Count} of {files.Count} files, {ByteSizes.Describe(filesToUpload.Sum(file => file.Size))}, into the package {PACKAGE_NAME} {version.Tag} on {NAME} ...");
        foreach (var file in files)
        {
            var copies = existingFiles.Where(copy => copy.Name == file.Name).ToList();
            var newestCopy = FindNewestCopy(existingFiles, file.Name);
            PackageFile keptCopy;
            if (newestCopy is not null && newestCopy.Sha256 == file.Sha256)
            {
                Console.WriteLine($"   - {file.Name} ({ByteSizes.Describe(file.Size)}) ... already there.");
                keptCopy = newestCopy;
            }
            else
                keptCopy = await UploadFileAsync(api, version, file);

            foreach (var copy in copies.Where(copy => copy.Id != keptCopy.Id))
                (await api.SendAsync(HttpMethod.Delete, $"{PROJECT_PATH}/packages/{copy.PackageId}/package_files/{copy.Id}")).EnsureSuccess($"delete an older copy of '{copy.Name}'");
        }
    }

    /// <summary>
    /// Uploads one file into the package version of the release, with up to three attempts.
    /// </summary>
    /// <remarks>
    /// GitLab answers with the SHA-256 of what arrived. A file which arrived damaged is deleted again at once, so that
    /// GitLab never serves it, and counts as a failed attempt.
    /// </remarks>
    /// <returns>The file as GitLab keeps it.</returns>
    private static async Task<PackageFile> UploadFileAsync(GitLabApi api, AppVersion version, ReleaseFile file)
    {
        var path = $"{PROJECT_PATH}/packages/generic/{PACKAGE_NAME}/{Uri.EscapeDataString(version.Tag)}/{Uri.EscapeDataString(file.Name)}?select=package_file";
        Console.Write($"   - {file.Name} ({ByteSizes.Describe(file.Size)}) ...");
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var answer = await api.UploadAsync(path, file.Path);
                if ((int)answer.Status >= 500)
                    throw new HttpRequestException($"GitLab answered with {answer.Description}.");

                if (!answer.IsSuccess)
                {
                    Console.WriteLine(" failed.");
                    throw new GitLabException($"GitLab refused '{file.Name}': {answer.Description}");
                }

                var uploadedFile = ReadPackageFile(answer.Json) ?? throw new GitLabException($"GitLab did not describe the uploaded file '{file.Name}'.");
                if (uploadedFile.Sha256 != file.Sha256)
                {
                    (await api.SendAsync(HttpMethod.Delete, $"{PROJECT_PATH}/packages/{uploadedFile.PackageId}/package_files/{uploadedFile.Id}")).EnsureSuccess($"delete the damaged copy of '{file.Name}'");
                    throw new InvalidDataException($"The file arrived with the SHA-256 {uploadedFile.Sha256} instead of {file.Sha256}.");
                }

                Console.WriteLine(" uploaded.");
                return uploadedFile;
            }
            catch (Exception exception) when (TransferFailures.IsTransient(exception))
            {
                Console.Write($" failed: {TransferFailures.Describe(exception)}");
                if (attempt >= MAX_UPLOAD_ATTEMPTS)
                {
                    Console.WriteLine();
                    throw new GitLabException($"Could not upload '{file.Name}' in {MAX_UPLOAD_ATTEMPTS} attempts. A second run continues where this one ended.");
                }

                Console.Write($" Retrying in {RETRY_DELAY.TotalSeconds:0} seconds ...");
                await Task.Delay(RETRY_DELAY);
            }
        }
    }

    /// <summary>
    /// Creates the release on GitLab, which makes GitLab announce the version, or completes the links of an existing one.
    /// </summary>
    private static async Task PublishReleaseAsync(GitLabApi api, MirroredRelease release, List<ReleaseFile> files, bool dryRun)
    {
        var tag = Uri.EscapeDataString(release.Version.Tag);
        var existingRelease = await api.SendAsync(HttpMethod.Get, $"{PROJECT_PATH}/releases/{tag}");
        if (existingRelease.Status is HttpStatusCode.NotFound)
        {
            if (dryRun)
            {
                Console.WriteLine($"- The command would then create the release {release.Version.Tag} on {NAME}, with links to all {files.Count} files.");
                return;
            }

            Console.WriteLine($"- Creating the release {release.Version.Tag} on {NAME} ...");
            var body = new JsonObject
            {
                ["tag_name"] = release.Version.Tag,
                ["name"] = $"Release {release.Version.Tag}",
                ["description"] = UpdateManifest.ReadNotes(release.Manifest),
                ["assets"] = new JsonObject { ["links"] = new JsonArray([.. files.Select(file => CreateLink(release.Version, file))]) },
            };

            (await api.SendAsync(HttpMethod.Post, $"{PROJECT_PATH}/releases", body)).EnsureSuccess($"create the release {release.Version.Tag}");
            return;
        }

        existingRelease.EnsureSuccess($"look up the release {release.Version.Tag}");
        var links = await api.ListAsync($"{PROJECT_PATH}/releases/{tag}/assets/links", $"list the links of the release {release.Version.Tag}");
        var changes = 0;
        foreach (var file in files)
        {
            var link = CreateLink(release.Version, file);
            var existingLink = links.FirstOrDefault(candidate => JsonFields.ReadString(candidate, "name") == file.Name);
            if (existingLink is not null && JsonFields.ReadString(existingLink, "url") == JsonFields.ReadString(link, "url") && JsonFields.ReadString(existingLink, "direct_asset_url")?.EndsWith($"/downloads/{file.Name}", StringComparison.Ordinal) is true)
                continue;

            changes++;
            if (dryRun)
                continue;

            var linkId = JsonFields.ReadInt64(existingLink, "id");
            (await (linkId is null
                ? api.SendAsync(HttpMethod.Post, $"{PROJECT_PATH}/releases/{tag}/assets/links", link)
                : api.SendAsync(HttpMethod.Put, $"{PROJECT_PATH}/releases/{tag}/assets/links/{linkId}", link))).EnsureSuccess($"set the link to '{file.Name}'");
        }

        Console.WriteLine(changes is 0
            ? $"- The release {release.Version.Tag} on {NAME} links to all files already."
            : $"- {(dryRun ? "The command would add or correct" : "Added or corrected")} {changes} links of the release {release.Version.Tag} on {NAME}.");
    }

    /// <summary>
    /// Removes the releases beyond the newest three from GitLab, and the packages which no release keeps.
    /// </summary>
    /// <remarks>
    /// Deleting a release keeps its tag, which belongs to the code mirror. The packages go after their releases, so
    /// that no release ever links to a missing file. Packages without a release kept, e.g., the remains of a run which
    /// failed, go as well. Releases whose tags are no versions stay untouched.
    /// </remarks>
    private static async Task RemoveOldReleasesAsync(GitLabApi api, AppVersion version, bool dryRun)
    {
        var releases = await api.ListAsync($"{PROJECT_PATH}/releases", "list the releases");
        var versionsOfReleases = releases.Select(release => AppVersion.FromTag(JsonFields.ReadString(release, "tag_name") ?? string.Empty)).OfType<AppVersion>().ToList();
        var versionsToKeep = versionsOfReleases.Append(version).Distinct().OrderDescending().Take(RELEASES_TO_KEEP).Append(version).ToHashSet();
        var obsoleteReleases = versionsOfReleases.Where(candidate => !versionsToKeep.Contains(candidate)).Order().ToList();

        var packages = (await api.ListAsync($"{PROJECT_PATH}/packages?package_type=generic&package_name={PACKAGE_NAME}", "list the packages"))
            .Where(package => JsonFields.ReadString(package, "name") == PACKAGE_NAME)
            .Where(package => AppVersion.FromTag(JsonFields.ReadString(package, "version") ?? string.Empty) is { } packageVersion && !versionsToKeep.Contains(packageVersion))
            .ToList();

        if (obsoleteReleases.Count is 0 && packages.Count is 0)
        {
            Console.WriteLine($"- No release to remove: {NAME} keeps the newest {RELEASES_TO_KEEP}.");
            return;
        }

        var obsoleteTags = string.Join(", ", obsoleteReleases.Select(release => release.Tag));
        var obsoletePackages = string.Join(", ", packages.Select(package => JsonFields.ReadString(package, "version")));
        if (dryRun)
        {
            Console.WriteLine($"- The command would remove these releases from {NAME}: {(obsoleteTags.Length is 0 ? "none" : obsoleteTags)}; and these package versions: {(obsoletePackages.Length is 0 ? "none" : obsoletePackages)}.");
            return;
        }

        Console.WriteLine($"- Removing the releases beyond the newest {RELEASES_TO_KEEP} from {NAME}: {(obsoleteTags.Length is 0 ? "none" : obsoleteTags)}; and these package versions: {(obsoletePackages.Length is 0 ? "none" : obsoletePackages)} ...");
        foreach (var release in obsoleteReleases)
            (await api.SendAsync(HttpMethod.Delete, $"{PROJECT_PATH}/releases/{Uri.EscapeDataString(release.Tag)}")).EnsureSuccess($"remove the release {release.Tag}");

        foreach (var package in packages)
            (await api.SendAsync(HttpMethod.Delete, $"{PROJECT_PATH}/packages/{JsonFields.ReadInt64(package, "id")}")).EnsureSuccess($"remove the package version {JsonFields.ReadString(package, "version")}");
    }

    /// <summary>
    /// Lists the files of the package version of a release, with all copies of each name.
    /// </summary>
    /// <returns>The files, or none when the package version does not exist yet.</returns>
    private static async Task<IReadOnlyList<PackageFile>> ListPackageFilesAsync(GitLabApi api, AppVersion version)
    {
        var packages = await api.ListAsync($"{PROJECT_PATH}/packages?package_type=generic&package_name={PACKAGE_NAME}", "list the packages");
        var package = packages.FirstOrDefault(candidate => JsonFields.ReadString(candidate, "name") == PACKAGE_NAME && JsonFields.ReadString(candidate, "version") == version.Tag);
        if (JsonFields.ReadInt64(package, "id") is not { } packageId)
            return [];

        var files = await api.ListAsync($"{PROJECT_PATH}/packages/{packageId}/package_files", $"list the files of the package {PACKAGE_NAME} {version.Tag}");
        return [.. files.Select(file => ReadPackageFile(file, packageId)).OfType<PackageFile>()];
    }

    /// <summary>
    /// Finds the copy of a file which GitLab serves, which is the one uploaded last.
    /// </summary>
    private static PackageFile? FindNewestCopy(IReadOnlyList<PackageFile> files, string name) => files.Where(file => file.Name == name).MaxBy(file => file.Id);

    private static PackageFile? ReadPackageFile(JsonNode? json, long? knownPackageId = null)
    {
        var id = JsonFields.ReadInt64(json, "id");
        var packageId = JsonFields.ReadInt64(json, "package_id") ?? knownPackageId;
        var name = JsonFields.ReadString(json, "file_name");
        var sha256 = JsonFields.ReadString(json, "file_sha256");
        if (id is null || packageId is null || name is null || sha256 is null)
            return null;

        return new(id.Value, packageId.Value, name, sha256.ToLowerInvariant());
    }

    /// <summary>
    /// Describes the link of a release to one of its files.
    /// </summary>
    /// <remarks>
    /// The direct asset path gives each file an address below the permalink of the latest release, the one which
    /// AI Studio asks for latest.json.
    /// </remarks>
    private static JsonObject CreateLink(AppVersion version, ReleaseFile file) => new()
    {
        ["name"] = file.Name,
        ["url"] = GetDownloadAddress(version, file.Name),
        ["direct_asset_path"] = $"/{file.Name}",
        ["link_type"] = file.Name == UpdateManifest.FILE_NAME || file.Name.EndsWith(".sig", StringComparison.Ordinal) ? "other" : "package",
    };

    /// <summary>
    /// A file of a package version on GitLab.
    /// </summary>
    /// <param name="Id">The ID of the file, which grows with each upload.</param>
    /// <param name="PackageId">The ID of the package version.</param>
    /// <param name="Name">The name of the file.</param>
    /// <param name="Sha256">The SHA-256 of the file, in lowercase hexadecimal digits.</param>
    private sealed record PackageFile(long Id, long PackageId, string Name, string Sha256);
}