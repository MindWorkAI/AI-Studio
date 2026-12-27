using System.Text.Json;

using AIStudio.Chat;
using AIStudio.Tools;
using AIStudio.Tools.FileSearch;

namespace AIStudio.Tests.Tools.FileSearch;

/// <summary>
/// Checks which folders the user may add to a chat, and what the AI may do in them.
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

        var additions = ChatSearchFolders.Add([ChatFolders.Read(chosen)], [drive + Path.DirectorySeparatorChar], ChatFolderAccess.READ_AND_WRITE, this.home, []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(additions.Folders, Is.EqualTo(new[] { ChatFolders.Read(chosen), ChatFolders.ReadAndWrite(drive) }), "The separator at the end goes, so the same folder never comes twice.");
            Assert.That(additions.Added, Is.EqualTo(new[] { drive }));
            Assert.That(additions.AlreadyChosen, Is.Empty);
            Assert.That(additions.Missing, Is.Empty);
            Assert.That(additions.Excluded, Is.Empty);
        }
    }

    [Test]
    public void AFolderTheChatHasAlreadyStaysAsItIs()
    {
        var first = this.CreateFolder("Erster");
        var second = this.CreateFolder("Zweiter");

        var additions = ChatSearchFolders.Add([ChatFolders.Read(first), ChatFolders.ReadAndWrite(second)], [first, second + Path.DirectorySeparatorChar], ChatFolderAccess.READ_AND_WRITE, this.home, []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(additions.Folders, Is.EqualTo(new[] { ChatFolders.Read(first), ChatFolders.ReadAndWrite(second) }), "The user gave each of them its right, and dropping it once more takes nothing back.");
            Assert.That(additions.Added, Is.Empty);
            Assert.That(additions.AlreadyChosen, Is.EqualTo(new[] { first, second }));
        }
    }

    [Test]
    public void AFolderDroppedTwiceAtOnceIsAddedOnce()
    {
        var folder = this.CreateFolder("Rechnungen");

        var additions = ChatSearchFolders.Add([], [folder, folder], ChatFolderAccess.READ, this.home, []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(additions.Folders, Is.EqualTo(new[] { ChatFolders.Read(folder) }));
            Assert.That(additions.AlreadyChosen, Is.EqualTo(new[] { folder }));
        }
    }

    [Test]
    public void AFolderWhichDoesNotExistOrIsNoFullPathIsRefused()
    {
        var gone = Path.Combine(this.testRoot, "fehlt");

        var additions = ChatSearchFolders.Add([], [gone, "Dokumente"], ChatFolderAccess.READ, this.home, []);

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

        var additions = ChatSearchFolders.Add([], [finances, taxes, documents], ChatFolderAccess.READ, this.home, ["*finanzen*/"]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(additions.Folders, Is.EqualTo(new[] { ChatFolders.Read(documents) }));
            Assert.That(additions.Excluded, Is.EqualTo(new[] { finances, taxes }));
        }
    }

    [Test]
    public void AFolderOutsideOfTheHomeFolderIsExcludedByItsOwnName()
    {
        var finances = this.CreateFolder("Finanzen");

        var additions = ChatSearchFolders.Add([], [finances], ChatFolderAccess.READ, this.home, ["*finanzen*/"]);

        Assert.That(additions.Excluded, Is.EqualTo(new[] { finances }));
    }

    [TestCase(false, ChatFolderAccess.READ)]
    [TestCase(true, ChatFolderAccess.READ_AND_WRITE)]
    public void AFolderIsOnlyWrittenIntoWhenTheUserAddedItWhileTheAIWritesFiles(bool writesFiles, ChatFolderAccess expectedAccess) => Assert.That(ChatSearchFolders.DefaultAccess(writesFiles), Is.EqualTo(expectedAccess));

    [Test]
    public void AFolderChosenOnAConfirmationGetsTheRightOfTheCallAndNeverLosesOne()
    {
        var reading = this.CreateFolder("Lesen");
        var writing = this.CreateFolder("Schreiben");
        var chosen = this.CreateFolder("Neu ä 日本");
        List<ChatFolder> folders = [ChatFolders.Read(reading + Path.DirectorySeparatorChar), ChatFolders.ReadAndWrite(writing)];

        ChatSearchFolders.Allow(folders, chosen, ChatFolderAccess.READ);
        ChatSearchFolders.Allow(folders, writing, ChatFolderAccess.READ);
        Assert.That(folders, Is.EqualTo(new[] { ChatFolders.Read(reading + Path.DirectorySeparatorChar), ChatFolders.ReadAndWrite(writing), ChatFolders.Read(chosen) }), "A search needs no right to write, and takes none away.");

        ChatSearchFolders.Allow(folders, reading, ChatFolderAccess.READ_AND_WRITE);
        Assert.That(folders, Is.EqualTo(new[] { ChatFolders.ReadAndWrite(reading + Path.DirectorySeparatorChar), ChatFolders.ReadAndWrite(writing), ChatFolders.Read(chosen) }), "The folder stays in its place instead of coming twice.");
    }

    [Test]
    public void TheUserSwitchesTheRightOfOneFolder()
    {
        var reading = ChatFolders.Read(this.CreateFolder("Lesen"));
        var writing = ChatFolders.ReadAndWrite(this.CreateFolder("Schreiben"));

        var opened = ChatSearchFolders.ToggleAccess([reading, writing], reading);
        var closed = ChatSearchFolders.ToggleAccess(opened, writing);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(opened, Is.EqualTo(new[] { ChatFolders.ReadAndWrite(reading.Path), writing }));
            Assert.That(closed, Is.EqualTo(new[] { ChatFolders.ReadAndWrite(reading.Path), ChatFolders.Read(writing.Path) }));
            Assert.That(reading.Access, Is.EqualTo(ChatFolderAccess.READ), "A copy of the chat may still hold the folder as it was.");
        }
    }

    [Test]
    public void TheFoldersAreStoredWithTheChat()
    {
        var chat = new ChatThread { Folders = [ChatFolders.Read("/Projekte ä ß 日本"), ChatFolders.ReadAndWrite("/Ablage")] };

        var json = JsonSerializer.Serialize(chat, WorkspaceBehaviour.JSON_OPTIONS);
        var loaded = JsonSerializer.Deserialize<ChatThread>(json, WorkspaceBehaviour.JSON_OPTIONS)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded.Folders, Is.EqualTo(chat.Folders));
            Assert.That(json, Does.Contain("\"READ_AND_WRITE\""), "By its name, so that another member never changes what a stored chat allows.");
        }
    }

    [Test]
    public void AFolderWithoutARightIsOnlyRead()
    {
        var loaded = JsonSerializer.Deserialize<ChatThread>("""{"Folders":[{"Path":"/Projekte"}]}""", WorkspaceBehaviour.JSON_OPTIONS)!;

        Assert.That(loaded.Folders, Is.EqualTo(new[] { ChatFolders.Read("/Projekte") }));
    }

    private string CreateFolder(string name) => Directory.CreateDirectory(Path.Combine(this.testRoot, name)).FullName;
}