using AIStudio.Tools.Mail;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks which paths change when a folder gets another name.
/// </summary>
[TestFixture]
public sealed class MailFolderRenameTests
{
    [TestCase("Archiv/Prüfung", "Archiv/Ablage")]
    [TestCase("Archiv/Prüfung/2026/日本", "Archiv/Ablage/2026/日本")]
    [TestCase("Archiv", "Archiv")]
    [TestCase("Archiv/Prüfung 2026", "Archiv/Prüfung 2026")]
    [TestCase("Archiv/Prüfungen/2026", "Archiv/Prüfungen/2026")]
    [TestCase("archiv/prüfung", "archiv/prüfung")]
    [TestCase("Archiv/Pru\u0308fung", "Archiv/Pru\u0308fung")]
    [TestCase("Projekte/Archiv/Prüfung", "Projekte/Archiv/Prüfung")]
    public void OnlyTheFolderAndThoseInsideItGetANewPath(string folderPath, string newPath)
    {
        var rename = new MailFolderRename("Archiv/Prüfung", "Archiv/Ablage", '/');

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rename.GetNewPath(folderPath), Is.EqualTo(newPath));
            Assert.That(rename.Affects(folderPath), Is.EqualTo(folderPath != newPath));
        }
    }

    [Test]
    public void AServerWithoutAHierarchyHasNoFoldersInside()
    {
        var rename = new MailFolderRename("Archiv", "Ablage", '\0');

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rename.GetNewPath("Archiv"), Is.EqualTo("Ablage"));
            Assert.That(rename.GetNewPath("Archiv/2026"), Is.EqualTo("Archiv/2026"));
        }
    }
}