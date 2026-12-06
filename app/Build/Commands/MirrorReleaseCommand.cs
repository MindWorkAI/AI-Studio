using Build.Tools;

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
        var command = new Command("mirror-release", "Fetch the latest promoted release, or one from a folder, and check that the update mirrors can serve it") { from };
        command.SetAction((parseResult, _) => new MirrorReleaseCommand().MirrorRelease(parseResult.GetValue(from)));
        return command;
    }

    public async Task<int> MirrorRelease(string? fromFolder)
    {
        if (!Environment.IsWorkingDirectoryValid())
            return 1;

        Console.WriteLine("==============================");
        Console.WriteLine("- Mirroring a release of AI Studio ...");

        var release = fromFolder is null ? await ReleaseCollector.FromGitHubAsync() : await ReleaseCollector.FromFolderAsync(fromFolder);
        if (release is null)
            return 1;

        Console.WriteLine("==============================");
        Console.WriteLine($"- {release.Version.Tag} is ready for the mirrors: {release.Files.Count} files and {UpdateManifest.FILE_NAME}, {ByteSizes.Describe(release.TotalSize)}, in '{release.Directory}'.");
        return 0;
    }
}