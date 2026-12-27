using AIStudio.Tools.Security;

namespace AIStudio.Tests.Tools.Security;

/// <summary>
/// Checks the short names of sources, which users copy into reports: they must not tell where somebody keeps a file.
/// </summary>
[TestFixture]
public sealed class PromptInjectionSourceTests
{
    [TestCase("/Users/ä/Handbücher/Größe 日本.pdf", "Handbooks: Größe 日本.pdf")]
    [TestCase(@"\\server\share\Handbücher\Größe 日本.pdf", "Handbooks: Größe 日本.pdf")]
    [TestCase("https://example.org/wiki/Mixing_console/", "Handbooks: Mixing_console")]
    [TestCase("Table 7, row 12", "Handbooks: Table 7, row 12")]
    [TestCase("/", "Handbooks")]
    [TestCase("", "Handbooks")]
    public void APassageOfADataSourceIsNamedWithoutItsFolder(string path, string expected)
    {
        var source = PromptInjectionSource.RetrievalContext("Handbooks", path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(source.NotificationLabel, Is.EqualTo(expected));
            Assert.That(source.Label, Is.EqualTo($"Handbooks: {path}"));
        }
    }

    [Test]
    public void AFileIsNamedWithoutItsFolderAndAPageWithItsWholeAddress()
    {
        var path = Path.Combine("Users", "ä", "Größe 日本.pdf");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PromptInjectionSource.FileContent(path).NotificationLabel, Is.EqualTo("Größe 日本.pdf"));
            Assert.That(PromptInjectionSource.ChatAttachment(path).NotificationLabel, Is.EqualTo("Größe 日本.pdf"));
            Assert.That(PromptInjectionSource.WebContent("https://example.org/a/b").NotificationLabel, Is.EqualTo("https://example.org/a/b"));
        }
    }
}