using AIStudio.Tools.Git;
using AIStudio.Tools.Services.Indexing;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks which changes in the Git folders of a folder data source start a run, so that a switch of
/// the branch is noticed, but not every Git command starts a run.
/// </summary>
[TestFixture]
public sealed class GitBranchWatchTests
{
    private static readonly string PARENT = Path.Combine(Path.GetTempPath(), "ai-studio-git-watch");

    private static readonly string ROOT = Path.Combine(PARENT, "Projekte ä ß € 日本 한");

    private static readonly string REPOSITORY = Path.Combine(ROOT, "app");

    private static readonly string GIT_DIRECTORY = Path.Combine(REPOSITORY, ".git");

    private static readonly GitWorkTreeState REPOSITORY_ON_MAIN = new(REPOSITORY, GIT_DIRECTORY, "main", false);

    [TestCase("HEAD", true)]
    [TestCase("logs/HEAD", false)]
    [TestCase("ORIG_HEAD", false)]
    [TestCase("FETCH_HEAD", false)]
    [TestCase("HEAD.lock", false)]
    [TestCase("index", false)]
    [TestCase("index.lock", false)]
    [TestCase("refs/heads/main", false)]
    public void OnlyTheHeadOfARepositoryStartsARun(string pathInGitDirectory, bool expected)
    {
        var watch = GitBranchWatch.Of([REPOSITORY_ON_MAIN]);
        var path = Path.Combine(GIT_DIRECTORY, pathInGitDirectory.Replace('/', Path.DirectorySeparatorChar));
        Assert.That(watch.IsRelevantPath(path), Is.EqualTo(expected), "A commit writes logs/HEAD and the ref of its branch, but leaves HEAD as it is.");
    }

    [Test]
    public void GitMovingItsNewHeadIntoPlaceStartsARun()
    {
        var watch = GitBranchWatch.Of([REPOSITORY_ON_MAIN]);
        var renamed = new RenamedEventArgs(WatcherChangeTypes.Renamed, GIT_DIRECTORY, "HEAD", "HEAD.lock");
        Assert.That(watch.IsRelevant(renamed), Is.True);
    }

    [Test]
    public void TheHeadOfARepositoryTheRunDidNotSeeStartsNoRun()
    {
        var watch = GitBranchWatch.Of([REPOSITORY_ON_MAIN]);
        Assert.That(watch.IsRelevantPath(Path.Combine(ROOT, "other", ".git", "HEAD")), Is.False, "A repository which is new to the data source shows with its files.");
    }

    [Test]
    public void TheEndOfTheWorkOfGitStartsARunOnlyWhereTheRunWaitedForIt()
    {
        var busyRepository = Path.Combine(ROOT, "busy");
        var busyGitDirectory = Path.Combine(busyRepository, ".git");
        var watch = GitBranchWatch.Of([REPOSITORY_ON_MAIN, new GitWorkTreeState(busyRepository, busyGitDirectory, "main", true)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watch.IsRelevant(new RenamedEventArgs(WatcherChangeTypes.Renamed, busyGitDirectory, "index", "index.lock")), Is.True);
            Assert.That(watch.IsRelevant(new FileSystemEventArgs(WatcherChangeTypes.Deleted, busyGitDirectory, "index.lock")), Is.True);
            Assert.That(watch.IsRelevant(new RenamedEventArgs(WatcherChangeTypes.Renamed, GIT_DIRECTORY, "index", "index.lock")), Is.False, "Git does this with almost every command, e.g. whenever an IDE asks for the status.");
        }
    }

    [Test]
    public void OnlyTheGitFoldersTheWatcherOfTheDataSourceDoesNotSeeGetAWatcherOfTheirOwn()
    {
        var enclosingGitDirectory = Path.Combine(PARENT, ".git");
        var linkedGitDirectory = Path.Combine(Path.GetTempPath(), "ai-studio-git-watch-main", ".git", "worktrees", "feature");
        var watch = GitBranchWatch.Of(
        [
            new GitWorkTreeState(PARENT, enclosingGitDirectory, "main", false),
            REPOSITORY_ON_MAIN,
            new GitWorkTreeState(Path.Combine(ROOT, "feature"), linkedGitDirectory, "feature", false),
        ]);

        Assert.That(watch.GetUnwatchedDirectories(ROOT, true), Is.EquivalentTo(new[] { enclosingGitDirectory, linkedGitDirectory }), "The repository around the folder and the Git folder of a linked work tree lie outside of it.");
    }

    [Test]
    public void ARepositoryWhoseFolderIsWatchedWithoutItsSubfoldersGetsAWatcherForItsGitFolder()
    {
        var watch = GitBranchWatch.Of([REPOSITORY_ON_MAIN]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watch.GetUnwatchedDirectories(REPOSITORY, false), Is.EqualTo(new[] { GIT_DIRECTORY }), "A watcher of the folder alone does not see .git/HEAD.");
            Assert.That(watch.GetUnwatchedDirectories(REPOSITORY, true), Is.Empty);
        }
    }
}