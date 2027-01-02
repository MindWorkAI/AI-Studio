using AIStudio.Tools;
using AIStudio.Tools.Mail.Trust;

namespace AIStudio.Tests.Tools.Mail.Trust;

/// <summary>
/// Checks the table of characters which look alike, as it comes with the app.
/// </summary>
[TestFixture]
public sealed class ConfusableCharactersTests
{
    private static readonly string[] FILES = [ConfusableCharacters.TABLE_PATH, "Tools/Mail/Trust/confusables-license.txt"];

    [Test]
    public async Task TheReleaseReadsTheSameTableAndItsLicense()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var file in FILES)
                Assert.That(await AppResources.ReadEmbeddedTextAsync(file), Is.EqualTo(await AppResources.ReadTextAsync(file)).And.Not.Empty, file);
        }
    }

    [Test]
    public async Task EveryLineOfTheTableIsRead()
    {
        var text = await AppResources.ReadTextAsync(ConfusableCharacters.TABLE_PATH);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("# Version: 18.0.0"), "Another version came in: check that the tests of DomainAppearance still hold.");
            Assert.That(text, Does.Contain($"# total: {ConfusableCharacters.Parse(text).Count}"), "The table names the number of its entries at its end.");
        }
    }

    [Test]
    public void ABrokenLineIsSkipped()
    {
        const string TABLE =
            """
            # A comment; with a semicolon
            0430 ;	0061 ;	MA	# CYRILLIC SMALL LETTER A
            XYZ ;	0061 ;	MA
            0431

            006D ;	0072 006E ;	MA
            """;

        var characters = ConfusableCharacters.Parse(TABLE);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(characters.Count, Is.EqualTo(2));
            Assert.That(characters.Reduce("\u0430m"), Is.EqualTo("arn"));
        }
    }
}