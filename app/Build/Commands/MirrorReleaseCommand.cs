namespace Build.Commands;

/// <summary>
/// Mirrors the latest promoted release of AI Studio to the update sources besides GitHub.
/// </summary>
/// <remarks>
/// AI Studio asks GitHub, updates.mindworkai.org, and GitLab for updates, in this order, and takes the first valid
/// answer; see "Updates come from several sources" in runtime/AGENTS.md. The pipeline publishes a release on GitHub
/// only. Once the maintainer has promoted it, this command brings it to the mirrors, from the computer of the
/// maintainer, so that no token and no key of the mirrors ever lies in the pipeline.
/// </remarks>
public sealed class MirrorReleaseCommand
{
    /// <summary>
    /// Defines the command "mirror-release".
    /// </summary>
    public static Command CreateCommand()
    {
        var from = new Option<string>("--from") { Description = "A folder with the files of the release, named as on its release page on GitHub, latest.json included. Without it, the command downloads the latest promoted release from GitHub" };
        var dryRun = new Option<bool>("--dry-run") { Description = "Check the release and the access to the mirrors, and show what the command would upload and remove, without changing anything" };
        var command = new Command("mirror-release", $"Mirror the latest promoted release, or one from a folder, to {UpdatesServerMirror.NAME} and {GitLabMirror.NAME}. Run it once a release is promoted. The command asks for the token of {GitLabMirror.NAME} unless {GitLabMirror.TOKEN_VARIABLE} holds it") { from, dryRun };
        command.SetAction((parseResult, _) => new MirrorReleaseCommand().MirrorRelease(parseResult.GetValue(from), parseResult.GetValue(dryRun)));
        return command;
    }

    public async Task<int> MirrorRelease(string? fromFolder, bool dryRun)
    {
        if (!Environment.IsWorkingDirectoryValid())
            return 1;

        Console.WriteLine("==============================");
        Console.WriteLine($"- {(dryRun ? "Dry run: checking" : "Mirroring")} a release of AI Studio ...");

        //
        // What the command needs on this computer is checked first, since the download from GitHub takes minutes:
        //
        if (!await UpdatesServerMirror.IsRsyncReadyAsync())
            return 1;

        var gitLabToken = GitLabMirror.ReadToken();
        var release = fromFolder is null ? await ReleaseCollector.FromGitHubAsync() : await ReleaseCollector.FromFolderAsync(fromFolder);
        if (release is null)
            return 1;

        //
        // A mirror which fails does not stop the other one: in an emergency, one mirror which serves the release is
        // worth more than none.
        //
        var serverOutcome = await UpdatesServerMirror.MirrorAsync(release, dryRun);
        var gitLabOutcome = await GitLabMirror.MirrorAsync(release, gitLabToken, dryRun);

        Console.WriteLine("==============================");
        Console.WriteLine($"- {(dryRun ? "Dry run for" : "Mirrored")} {release.Version.Tag}:");
        Console.WriteLine($"   - {UpdatesServerMirror.NAME}: {serverOutcome.Description}");
        Console.WriteLine($"   - {GitLabMirror.NAME}: {gitLabOutcome.Description}");
        if (release.IsDownloaded)
            Console.WriteLine($"- The downloads stay in '{release.Directory}' for the next run.");

        return serverOutcome.IsSuccess && gitLabOutcome.IsSuccess ? 0 : 1;
    }
}