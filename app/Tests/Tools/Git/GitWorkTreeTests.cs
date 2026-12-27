using System.Text;

using AIStudio.Tools.Git;

namespace AIStudio.Tests.Tools.Git;

/// <summary>
/// Checks that AI Studio reads the checked out branch of a Git work tree from the files Git keeps.
/// </summary>
[TestFixture]
public sealed class GitWorkTreeTests
{
    private string testRoot = string.Empty;

    [SetUp]
    public void CreateTestRoot() => this.testRoot = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ai-studio-git-{Guid.NewGuid():N}")).FullName;

    [TearDown]
    public void DeleteTestRoot()
    {
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public void TheBranchOfARepositoryIsRead()
    {
        var repository = this.CreateRepository("repository", "ref: refs/heads/main\n");

        var state = GitWorkTree.TryRead(repository);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state, Is.Not.Null);
            Assert.That(state!.WorkTreePath, Is.EqualTo(repository));
            Assert.That(state.GitDirectory, Is.EqualTo(Path.Combine(repository, GitWorkTree.MARKER_NAME)));
            Assert.That(state.Branch, Is.EqualTo("main"));
            Assert.That(state.IsGitAtWork, Is.False);
        }
    }

    [Test]
    public void AFolderWithoutGitIsNoWorkTree()
    {
        var folder = Directory.CreateDirectory(Path.Combine(this.testRoot, "documents")).FullName;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(GitWorkTree.TryRead(folder), Is.Null);
            Assert.That(GitWorkTree.TryRead(Path.Combine(this.testRoot, "missing")), Is.Null);
        }
    }

    [Test]
    public void ASubfolderBelongsToTheRepositoryAroundIt()
    {
        var repository = this.CreateRepository("repository", "ref: refs/heads/main\n");
        var subfolder = Directory.CreateDirectory(Path.Combine(repository, "docs", "guide")).FullName;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(GitWorkTree.TryRead(subfolder), Is.Null, "The subfolder itself has no .git entry.");
            Assert.That(GitWorkTree.FindContaining(subfolder)?.WorkTreePath, Is.EqualTo(repository));
            Assert.That(GitWorkTree.FindContaining(repository)?.WorkTreePath, Is.EqualTo(repository), "The folder itself counts as well.");
        }
    }

    [Test]
    public void TheInnermostOfNestedRepositoriesHoldsAFolder()
    {
        var outer = this.CreateRepository("outer", "ref: refs/heads/main\n");
        var inner = this.CreateRepository(Path.Combine("outer", "modules", "inner"), "ref: refs/heads/develop\n");
        var folderOfInner = Directory.CreateDirectory(Path.Combine(inner, "src")).FullName;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(GitWorkTree.FindContaining(folderOfInner)?.WorkTreePath, Is.EqualTo(inner));
            Assert.That(GitWorkTree.FindContaining(folderOfInner)?.Branch, Is.EqualTo("develop"));
            Assert.That(GitWorkTree.FindContaining(Path.Combine(outer, "modules"))?.WorkTreePath, Is.EqualTo(outer));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ALinkedWorkTreeFindsItsGitDirectory(bool relative)
    {
        this.CreateRepository("repository", "ref: refs/heads/main\n");
        var linkedGitDirectory = Directory.CreateDirectory(Path.Combine(this.testRoot, "repository", GitWorkTree.MARKER_NAME, "worktrees", "feature")).FullName;
        File.WriteAllText(Path.Combine(linkedGitDirectory, "HEAD"), "ref: refs/heads/feature/login\n");

        var workTree = Directory.CreateDirectory(Path.Combine(this.testRoot, "feature")).FullName;
        var target = relative ? Path.Combine("..", "repository", GitWorkTree.MARKER_NAME, "worktrees", "feature") : linkedGitDirectory;
        File.WriteAllText(Path.Combine(workTree, GitWorkTree.MARKER_NAME), $"gitdir: {target}\n");

        var state = GitWorkTree.TryRead(workTree);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state?.GitDirectory, Is.EqualTo(linkedGitDirectory));
            Assert.That(state?.Branch, Is.EqualTo("feature/login"));
        }
    }

    [Test]
    public void AGitFileWhichNamesNoFolderIsNoWorkTree()
    {
        var folder = Directory.CreateDirectory(Path.Combine(this.testRoot, "folder")).FullName;
        File.WriteAllText(Path.Combine(folder, GitWorkTree.MARKER_NAME), "not what Git writes\n");

        Assert.That(GitWorkTree.TryRead(folder), Is.Null);
    }

    [Test]
    public void ADetachedHeadNamesNoBranch()
    {
        var repository = this.CreateRepository("repository", "4b825dc642cb6eb9a060e54bf8d69288fbee4904\n");

        var state = GitWorkTree.TryRead(repository);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(state, Is.Not.Null, "A detached HEAD is still a work tree.");
            Assert.That(state!.Branch, Is.Null);
        }
    }

    [Test]
    public void AMissingHeadNamesNoBranch()
    {
        var repository = this.CreateRepository("repository", null);

        Assert.That(GitWorkTree.TryRead(repository)?.Branch, Is.Null);
    }

    [Test]
    public void AHeadWhichIsNoUtf8NamesNoBranch()
    {
        var repository = this.CreateRepository("repository", null);
        File.WriteAllBytes(Path.Combine(repository, GitWorkTree.MARKER_NAME, "HEAD"), [.. "ref: refs/heads/"u8, 0xC3, 0x28, (byte)'\n']);

        Assert.That(GitWorkTree.TryRead(repository)?.Branch, Is.Null, "A name which is no valid UTF-8 is not guessed.");
    }

    [Test]
    public void TheIndexLockTellsThatGitIsAtWork()
    {
        var repository = this.CreateRepository("repository", "ref: refs/heads/main\n");
        File.WriteAllBytes(Path.Combine(repository, GitWorkTree.MARKER_NAME, "index.lock"), []);

        Assert.That(GitWorkTree.TryRead(repository)?.IsGitAtWork, Is.True);
    }

    [TestCase("ä")]
    [TestCase("ß")]
    [TestCase("€")]
    [TestCase("é")]
    [TestCase("ø")]
    [TestCase("ş")]
    [TestCase("ł")]
    [TestCase("ж")]
    [TestCase("日本")]
    [TestCase("한")]
    public void BranchNamesBeyondAsciiAreRead(string name)
    {
        var branch = $"feature/{name}";
        var repository = this.CreateRepository("repository", null);
        File.WriteAllBytes(Path.Combine(repository, GitWorkTree.MARKER_NAME, "HEAD"), Encoding.UTF8.GetBytes($"ref: refs/heads/{branch}\n"));

        Assert.That(GitWorkTree.TryRead(repository)?.Branch, Is.EqualTo(branch));
    }

    [Test]
    public void ADecomposedBranchNameIsReadComposed()
    {
        var composed = "feature/ä";
        var decomposed = composed.Normalize(NormalizationForm.FormD);
        Assert.That(decomposed, Is.Not.EqualTo(composed), "The test needs the decomposed form.");

        var repository = this.CreateRepository("repository", null);
        File.WriteAllBytes(Path.Combine(repository, GitWorkTree.MARKER_NAME, "HEAD"), Encoding.UTF8.GetBytes($"ref: refs/heads/{decomposed}\n"));

        Assert.That(GitWorkTree.TryRead(repository)?.Branch, Is.EqualTo(composed), "Both forms name the same branch.");
    }

    private string CreateRepository(string relativePath, string? head)
    {
        var repository = Path.Combine(this.testRoot, relativePath);
        var gitDirectory = Directory.CreateDirectory(Path.Combine(repository, GitWorkTree.MARKER_NAME)).FullName;
        if (head is not null)
            File.WriteAllText(Path.Combine(gitDirectory, "HEAD"), head);

        return Path.GetFullPath(repository);
    }
}