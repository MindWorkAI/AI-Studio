using AIStudio.Tools.FileSearch;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks which folders the user may add to the file search of a chat.
/// </summary>
/// <remarks>
/// The folder dialog, a dropped folder, and the confirmation of a call all add folders this way, so
/// these rules hold for each of them.
/// </remarks>
[TestFixture]
public sealed class ChatSearchFoldersTests
{
    private string testRoot = string.Empty;
    private string home = string.Empty;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-chat-search-folders-{Guid.NewGuid():N}");
        this.home = Directory.CreateDirectory(Path.Combine(this.testRoot, "home")).FullName;
    }

    [TearDown]
    public void DeleteTestRoot()
    {
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public void ANewFolderIsAddedUnderItsFullPathAfterThoseChosenBefore()
    {
        var chosen = this.CreateFolder("Projekte");
        var drive = this.CreateFolder("Laufwerk ä ß € é ø ş ł ж 日本 한");

        var additions = ChatSearchFolders.Add([chosen], [drive + Path.DirectorySeparatorChar], this.home, []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(additions.Folders, Is.EqualTo(new[] { chosen, drive }), "The separator at the end goes, so the same folder never comes twice.");
            Assert.That(additions.Added, Is.EqualTo(new[] { drive }));
            Assert.That(additions.AlreadyChosen, Is.Empty);
            Assert.That(additions.Missing, Is.Empty);
            Assert.That(additions.Excluded, Is.Empty);
        }
    }

    [Test]
    public void AFolderTheChatSearchesAlreadyStaysWhereItIs()
    {
        var first = this.CreateFolder("Erster");
        var second = this.CreateFolder("Zweiter");

        var additions = ChatSearchFolders.Add([first, second], [first, second + Path.DirectorySeparatorChar], this.home, []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(additions.Folders, Is.EqualTo(new[] { first, second }));
            Assert.That(additions.Added, Is.Empty);
            Assert.That(additions.AlreadyChosen, Is.EqualTo(new[] { first, second }));
        }
    }

    [Test]
    public void AFolderDroppedTwiceAtOnceIsAddedOnce()
    {
        var folder = this.CreateFolder("Rechnungen");

        var additions = ChatSearchFolders.Add([], [folder, folder], this.home, []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(additions.Folders, Is.EqualTo(new[] { folder }));
            Assert.That(additions.AlreadyChosen, Is.EqualTo(new[] { folder }));
        }
    }

    [Test]
    public void AFolderWhichDoesNotExistOrIsNoFullPathIsRefused()
    {
        var gone = Path.Combine(this.testRoot, "fehlt");

        var additions = ChatSearchFolders.Add([], [gone, "Dokumente"], this.home, []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(additions.Folders, Is.Empty);
            Assert.That(additions.Missing, Is.EqualTo(new[] { gone, "Dokumente" }), "A refused folder is named as the user gave it.");
        }
    }

    [Test]
    public void AnExcludedFolderIsRefusedAlsoWhenAFolderAboveItIsExcluded()
    {
        var finances = Directory.CreateDirectory(Path.Combine(this.home, "Finanzen")).FullName;
        var taxes = Directory.CreateDirectory(Path.Combine(finances, "Steuer 2026")).FullName;
        var documents = Directory.CreateDirectory(Path.Combine(this.home, "Dokumente")).FullName;

        var additions = ChatSearchFolders.Add([], [finances, taxes, documents], this.home, ["*finanzen*/"]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(additions.Folders, Is.EqualTo(new[] { documents }));
            Assert.That(additions.Excluded, Is.EqualTo(new[] { finances, taxes }));
        }
    }

    [Test]
    public void AFolderOutsideOfTheHomeFolderIsExcludedByItsOwnName()
    {
        var finances = this.CreateFolder("Finanzen");

        var additions = ChatSearchFolders.Add([], [finances], this.home, ["*finanzen*/"]);

        Assert.That(additions.Excluded, Is.EqualTo(new[] { finances }));
    }

    private string CreateFolder(string name) => Directory.CreateDirectory(Path.Combine(this.testRoot, name)).FullName;
}