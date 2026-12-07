using AIStudio.Tools.TemplatePlaceholders;
using AIStudio.Tools.Word;

namespace AIStudio.Tests.Tools.Word;

/// <summary>
/// Checks that Word knows how to make every placeholder which AI Studio makes itself.
/// </summary>
[TestFixture]
public sealed class WordGeneratedPlaceholdersTests
{
    [Test]
    public void EveryGeneratedPlaceholderOfTheCatalogHasAForm()
    {
        var generated = PlaceholderCatalog.CATALOG.Where(placeholder => placeholder.Kind is TemplatePlaceholderKind.GENERATED).Select(placeholder => placeholder.Name).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(generated.Where(name => !WordGeneratedPlaceholders.FORMS.ContainsKey(name)), Is.Empty, "Word would not know how to make these placeholders.");
            Assert.That(WordGeneratedPlaceholders.FORMS.Keys.Where(name => !generated.Contains(name)), Is.Empty, "These forms belong to no placeholder of the kind GENERATED.");
        }
    }

    [Test]
    public void ATableOfContentsTakesParagraphsOfItsOwn()
    {
        Assert.That(PlaceholderCatalog.TryFind("toc", out var placeholder), Is.True);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(WordGeneratedPlaceholders.TakesParagraphs(placeholder!), Is.True);
            Assert.That(WordGeneratedPlaceholders.IsField(placeholder!), Is.False);
        }
    }
}