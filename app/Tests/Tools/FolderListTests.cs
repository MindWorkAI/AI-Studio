using AIStudio.Tools;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks how a list of folders is read, checked, resolved on this computer, and extended by a folder the user
/// chose.
/// </summary>
/// <remarks>
/// The tests pass a home folder of their own below a temporary folder, never the home folder of whoever runs them,
/// and set environment variables under names nobody else uses.
/// </remarks>
[TestFixture]
public sealed class FolderListTests
{
    /// <summary>
    /// A full path of another system than the one running the tests: valid in a list, but no folder here.
    /// </summary>
    private static readonly string PATH_OF_ANOTHER_SYSTEM = OperatingSystem.IsWindows() ? "/Users/Shared" : @"C:\_Data";

    private string testRoot = string.Empty;
    private string home = string.Empty;
    private string variableName = string.Empty;

    [SetUp]
    public void CreateTestRoot()
    {
        this.testRoot = Path.Combine(Path.GetTempPath(), $"ai-studio-folder-list-{Guid.NewGuid():N}");
        this.home = Directory.CreateDirectory(Path.Combine(this.testRoot, "home")).FullName;
        this.variableName = $"AI_STUDIO_TEST_{Guid.NewGuid():N}";
    }

    [TearDown]
    public void DeleteTestRoot()
    {
        Environment.SetEnvironmentVariable(this.variableName, null);
        if (Directory.Exists(this.testRoot))
            Directory.Delete(this.testRoot, true);
    }

    [Test]
    public void AListIsSplitAtSemicolonsAndLineBreaks()
    {
        var entries = FolderList.Parse("~;  C:\\_Data ;\n%USERPROFILE%\\Documents\r\n;; ~");

        Assert.That(entries, Is.EqualTo(new[] { "~", @"C:\_Data", @"%USERPROFILE%\Documents" }), "Empty entries and repeated ones are dropped, and the order stays.");
    }

    [TestCase("~")]
    [TestCase("~/Documents")]
    [TestCase(@"~\Documents")]
    [TestCase(@"%USERPROFILE%\Documents")]
    [TestCase("%HOME%/Projekte ä ß 日本")]
    [TestCase(@"C:\_Data")]
    [TestCase("c:/Daten")]
    [TestCase(@"\\server\share\Abteilung")]
    [TestCase("/Users/Shared")]
    public void AFullPathOfAnySystemOrAPlaceholderIsAValidEntry(string entry) =>
        Assert.That(FolderList.Validate(entry), Is.Null, "An organization may write one list for all of its computers.");

    [TestCase("Documents")]
    [TestCase("./Projekte")]
    [TestCase(@"..\Daten")]
    [TestCase("~user/Documents")]
    [TestCase(@"Daten\%USERNAME%")]
    [TestCase("C:Daten")]
    [TestCase("50% Rabatt/20%")]
    public void ARelativeEntryIsInvalid(string entry)
    {
        var issue = FolderList.Validate($"~; {entry}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(issue, Is.Not.Null, "A relative entry would depend on where AI Studio happens to run.");
            Assert.That(issue, Does.Contain(entry), "The message names the entry.");
        }
    }

    [Test]
    public void AnEmptyListIsValid() => Assert.That(FolderList.Validate(string.Empty), Is.Null);

    [Test]
    public void TheHomeFolderPlaceholderNamesTheHomeFolderAndTheFoldersInIt()
    {
        var entries = FolderList.Resolve(["~", "~/Documents", @"~\Projekte ä ß 日本"], this.home);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries.Select(entry => entry.FullPath), Is.EqualTo(new[] { this.home, Path.Combine(this.home, "Documents"), Path.Combine(this.home, "Projekte ä ß 日本") }));
            Assert.That(entries.Select(entry => entry.Issue), Is.All.EqualTo(FolderListEntryIssue.NONE));
            Assert.That(entries.Select(entry => entry.Text), Is.EqualTo(new[] { "~", "~/Documents", @"~\Projekte ä ß 日本" }), "The entry keeps how the list writes it.");
        }
    }

    [Test]
    public void WithoutAHomeFolderTheHomeFolderPlaceholderNamesNoFolder()
    {
        var entry = FolderList.Resolve("~/Documents", homeFolder: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.FullPath, Is.Null);
            Assert.That(entry.Issue, Is.EqualTo(FolderListEntryIssue.NO_HOME_FOLDER));
        }
    }

    [Test]
    public void AVariableIsReplacedByItsValueOnThisComputer()
    {
        var folder = Path.Combine(this.testRoot, "Daten Ma\u0308rz ß 日本");
        Environment.SetEnvironmentVariable(this.variableName, folder);

        var entry = FolderList.Resolve($"%{this.variableName}%{Path.DirectorySeparatorChar}Abteilung", this.home);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.Issue, Is.EqualTo(FolderListEntryIssue.NONE));
            Assert.That(entry.FullPath, Is.EqualTo(Path.Combine(folder, "Abteilung")), "A decomposed letter stays as the variable holds it.");
        }
    }

    [TestCase(null)]
    [TestCase("")]
    public void AVariableWhichIsNotSetNamesNoFolder(string? value)
    {
        Environment.SetEnvironmentVariable(this.variableName, value);

        var entry = FolderList.Resolve($"%{this.variableName}%/Documents", this.home);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.FullPath, Is.Null, "An empty value would turn the entry into /Documents, a folder of somebody else.");
            Assert.That(entry.Issue, Is.EqualTo(FolderListEntryIssue.VARIABLE_NOT_SET));
            Assert.That(entry.MissingVariable, Is.EqualTo(this.variableName));
        }
    }

    [Test]
    public void AFullPathOfAnotherSystemNamesNoFolderHere()
    {
        var entry = FolderList.Resolve(PATH_OF_ANOTHER_SYSTEM, this.home);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.FullPath, Is.Null);
            Assert.That(entry.Issue, Is.EqualTo(FolderListEntryIssue.NO_PATH_OF_THIS_SYSTEM));
        }
    }

    [Test]
    public void ARelativeEntryNamesNoFolder() => Assert.That(FolderList.Resolve("Documents", this.home).Issue, Is.EqualTo(FolderListEntryIssue.NO_FULL_PATH));

    [Test]
    public void AFullPathOfThisSystemNamesItsFolder()
    {
        var folder = Path.Combine(this.testRoot, "Ablage ä ß € é ø ş ł ж 日本 한");

        var entry = FolderList.Resolve(folder + Path.DirectorySeparatorChar, this.home);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.FullPath, Is.EqualTo(folder), "A separator at the end is dropped.");
            Assert.That(FolderList.HasPlaceholder(entry.Text), Is.False, "The editor shows such an entry once, as it is.");
            Assert.That(FolderList.DescribeIssue(entry, folderExists: false), Is.Not.Null, "A folder which does not exist right now gets a word in the editor.");
            Assert.That(FolderList.DescribeIssue(entry, folderExists: true), Is.Null);
        }
    }

    [Test]
    public void TheHomeFolderJoinsTheListAsItsPlaceholder()
    {
        var result = FolderList.TryAdd(string.Empty, this.home + Path.DirectorySeparatorChar, this.home, out var newText);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(FolderListAddResult.ADDED));
            Assert.That(newText, Is.EqualTo("~"), "So the list reads as its default does.");
        }
    }

    [Test]
    public void AnyOtherFolderJoinsTheListByItsFullPath()
    {
        var folder = Path.Combine(this.testRoot, "Projekte Ma\u0308rz");

        var result = FolderList.TryAdd("~", folder, this.home, out var newText);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(FolderListAddResult.ADDED));
            Assert.That(FolderList.Parse(newText), Is.EqualTo(new[] { "~", folder }));
        }
    }

    [Test]
    public void AFolderWhichTheListNamesAlreadyThroughAPlaceholderDoesNotJoinAgain()
    {
        var result = FolderList.TryAdd("~/Documents", Path.Combine(this.home, "Documents"), this.home, out var newText);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(FolderListAddResult.ALREADY_LISTED));
            Assert.That(newText, Is.EqualTo("~/Documents"), "The list stays as it was.");
        }
    }

    [Test]
    public void AFolderWithASemicolonInItsPathCannotJoinTheList()
    {
        var result = FolderList.TryAdd("~", Path.Combine(this.testRoot, "Kunden; Archiv"), this.home, out var newText);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(FolderListAddResult.SEPARATOR_IN_PATH), "The semicolon would split the folder into two entries.");
            Assert.That(newText, Is.EqualTo("~"));
        }
    }

    [TestCase("~", ExpectedResult = true)]
    [TestCase("~/Documents", ExpectedResult = true)]
    [TestCase(@"%USERPROFILE%\Documents", ExpectedResult = true)]
    [TestCase(@"D:\%USERNAME%\Daten", ExpectedResult = true)]
    [TestCase(@"C:\_Data", ExpectedResult = false)]
    [TestCase("/Users/Shared/50% Rabatt", ExpectedResult = false)]
    public bool AnEntryWithAPlaceholderShowsTheFolderItStandsFor(string entry) => FolderList.HasPlaceholder(entry);
}