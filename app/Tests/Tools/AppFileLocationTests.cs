using AIStudio.Tools;

namespace AIStudio.Tests.Tools;

/// <summary>
/// Checks which folders the list of attached files names instead of showing their path: those AI Studio keeps in its
/// data directory, and never one of the user.
/// </summary>
/// <remarks>
/// Only paths are compared, so no folder needs to exist.
/// </remarks>
[TestFixture]
public sealed class AppFileLocationTests
{
    private static readonly string DATA_DIRECTORY = Path.Join(Path.GetTempPath(), "ai-studio-locations", "data");

    private static readonly string CHAT_ID = Guid.NewGuid().ToString();

    private static string InData(params string[] segments) => Path.Join([DATA_DIRECTORY, ..segments]);

    [TestCase(new[] { "tmp", "0f8fad5bd9cb469fa16570867728950e", "Interview-0001.md" }, AppFileLocation.TEMPORARY_FOLDER)]
    [TestCase(new[] { "tmp", "0f8fad5bd9cb469fa16570867728950e.pdf" }, AppFileLocation.TEMPORARY_FOLDER)]
    [TestCase(new[] { "tempChats", "{chat}", "attachments", "transcripts", "Interview-0001.md" }, AppFileLocation.CHAT_TRANSCRIPTS)]
    [TestCase(new[] { "workspaces", "{chat}", "{chat}", "attachments", "transcripts", "Interview-0001.md" }, AppFileLocation.CHAT_TRANSCRIPTS)]
    [TestCase(new[] { "tempChats", "{chat}", "attachments", "web-documents", "Paper-0001.pdf" }, AppFileLocation.CHAT_WEB_DOCUMENTS)]
    [TestCase(new[] { "workspaces", "{chat}", "{chat}", "attachments", "web-documents", "Paper-0001.pdf" }, AppFileLocation.CHAT_WEB_DOCUMENTS)]
    [TestCase(new[] { "tempChats", "{chat}", "attachments", "unknown-kind", "Notes.md" }, AppFileLocation.DATA_DIRECTORY)]
    [TestCase(new[] { "tempChats", "{chat}", "attachments", "transcripts", "nested", "Interview-0001.md" }, AppFileLocation.DATA_DIRECTORY)]
    [TestCase(new[] { "plugins", ".config", "{chat}", "attachments", "export", "Policy.pdf" }, AppFileLocation.PLUGIN_FOLDER)]
    [TestCase(new[] { "beyondFactsLab", "{chat}", "materials", "Notes.txt" }, AppFileLocation.DATA_DIRECTORY)]
    [TestCase(new[] { "Notes ä ß € é ø ş ł ж 日本 한.md" }, AppFileLocation.DATA_DIRECTORY)]
    public void AFileOfAIStudioIsNamedByItsFolder(string[] segments, AppFileLocation expected)
    {
        var path = InData(segments.Select(segment => segment.Replace("{chat}", CHAT_ID)).ToArray());

        Assert.That(AppFileLocation.Of(path, DATA_DIRECTORY), Is.EqualTo(expected));
    }

    [Test]
    public void AFileOfTheUserKeepsItsFolder()
    {
        var path = Path.Join(Path.GetTempPath(), "ai-studio-locations", "Documents", "tmp", "Report.pdf");

        Assert.That(AppFileLocation.Of(path, DATA_DIRECTORY), Is.EqualTo(AppFileLocation.OUTSIDE_DATA_DIRECTORY));
    }

    [Test]
    public void APathWhichLeadsOutOfTheDataDirectoryIsOutside()
    {
        var path = InData("tmp", "..", "..", "Documents", "Report.pdf");

        Assert.That(AppFileLocation.Of(path, DATA_DIRECTORY), Is.EqualTo(AppFileLocation.OUTSIDE_DATA_DIRECTORY));
    }

    [Test]
    public void AFolderWhoseNameOnlyStartsLikeTheDataDirectoryIsOutside()
    {
        var path = Path.Join($"{DATA_DIRECTORY}-backup", "tmp", "Report.pdf");

        Assert.That(AppFileLocation.Of(path, DATA_DIRECTORY), Is.EqualTo(AppFileLocation.OUTSIDE_DATA_DIRECTORY));
    }

    [Test]
    public void WithoutAKnownDataDirectoryEveryFileIsOutside()
    {
        Assert.That(AppFileLocation.Of(InData("tmp", "Report.pdf"), null), Is.EqualTo(AppFileLocation.OUTSIDE_DATA_DIRECTORY));
    }

    [Test]
    public void ARelativePathIsOutside()
    {
        Assert.That(AppFileLocation.Of(Path.Join("tmp", "Report.pdf"), DATA_DIRECTORY), Is.EqualTo(AppFileLocation.OUTSIDE_DATA_DIRECTORY));
    }

    [Test]
    public void ADataDirectoryWithCharactersBeyondAsciiIsFound()
    {
        var dataDirectory = Path.Join(Path.GetTempPath(), "ai-studio-locations", "Daten ä ß 日本 한 ж");
        var path = Path.Join(dataDirectory, "tempChats", CHAT_ID, "attachments", "transcripts", "Gespräch-0001.md");

        Assert.That(AppFileLocation.Of(path, dataDirectory), Is.EqualTo(AppFileLocation.CHAT_TRANSCRIPTS));
    }

    [Test]
    public void OnlyTheFoldersOfAIStudioHaveAName()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var location in Enum.GetValues<AppFileLocation>())
            {
                if (location is AppFileLocation.OUTSIDE_DATA_DIRECTORY)
                    Assert.That(location.Label, Is.Null, "A folder of the user is named by its path, which the user knows.");
                else
                    Assert.That(location.Label, Is.Not.Null.And.Not.Empty, $"{location} needs a name for the user.");
            }
        }
    }

    [Test]
    public void TheFoldersOfTheUserComeFirst()
    {
        Assert.That(Enum.GetValues<AppFileLocation>().Min(), Is.EqualTo(AppFileLocation.OUTSIDE_DATA_DIRECTORY), "The list of attached files sorts by location.");
    }
}