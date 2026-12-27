using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tests.Tools.TemplatePlaceholders;

/// <summary>
/// Checks the catalog of placeholders: its names are valid markers and unique, its descriptions tell a model what each
/// one holds, and its rows and blocks follow the rules of their names.
/// </summary>
[TestFixture]
public sealed class PlaceholderCatalogTests
{
    /// <summary>
    /// How many characters a description takes at most, so that a prompt of many placeholders stays short.
    /// </summary>
    private const int MAX_DESCRIPTION_LENGTH = 300;

    [Test]
    public void EveryNameIsAMarkerOfItself()
    {
        Assert.That(PlaceholderCatalog.CATALOG.Where(placeholder => PlaceholderMarkers.Find($"{{{{{placeholder.Name}}}}}") is not [{ Placeholder: { } found }] || found != placeholder).Select(placeholder => placeholder.Name), Is.Empty);
    }

    [Test]
    public void NoTwoNamesDifferOnlyInLetterCase()
    {
        var duplicates = PlaceholderCatalog.CATALOG.GroupBy(placeholder => placeholder.Name, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1).Select(group => group.Key);
        Assert.That(duplicates, Is.Empty);
    }

    [Test]
    public void EveryDescriptionIsAShortPhrase()
    {
        var unfit = PlaceholderCatalog.CATALOG.Where(placeholder => placeholder.Description.Trim().Length is 0 or > MAX_DESCRIPTION_LENGTH || placeholder.Description.Contains('\n') || placeholder.Description.EndsWith('.') || char.IsUpper(placeholder.Description[0]));
        Assert.That(unfit.Select(placeholder => placeholder.Name), Is.Empty, "A description continues a sentence of the prompt, so it starts in lowercase and ends without a period.");
    }

    [Test]
    public void NamesStartLowercaseInEverySegment()
    {
        Assert.That(PlaceholderCatalog.CATALOG.Where(placeholder => placeholder.Name.Split('.').Any(segment => !char.IsAsciiLetterLower(segment[0]))).Select(placeholder => placeholder.Name), Is.Empty);
    }

    [Test]
    public void ANameHasAtMostOnePrefix()
    {
        Assert.That(PlaceholderCatalog.CATALOG.Where(placeholder => placeholder.Name.Count(character => character is '.') > 1).Select(placeholder => placeholder.Name), Is.Empty);
    }

    [Test]
    public void EveryRowCollectionHasFieldsAndIsSingular()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var collection in PlaceholderCatalog.ROW_COLLECTIONS)
            {
                Assert.That(PlaceholderCatalog.CATALOG.Count(placeholder => PlaceholderCatalog.CollectionOf(placeholder.Name) == collection), Is.GreaterThan(1), collection);
                Assert.That(collection, Does.Not.EndWith("s"), "The plural stands for the whole list as one block.");
            }
        }
    }

    [Test]
    public void ARowFieldIsNoGeneratedValue()
    {
        Assert.That(PlaceholderCatalog.CATALOG.Where(placeholder => PlaceholderCatalog.CollectionOf(placeholder.Name) is not null && placeholder.Kind is TemplatePlaceholderKind.GENERATED), Is.Empty);
    }

    [Test]
    public void TheWholeListOfARowCollectionIsABlock()
    {
        var blocks = new[] { "actionItems", "lineItems", "milestones", "risks", "revisions" };
        Assert.That(blocks.Select(name => PlaceholderCatalog.TryFind(name, out var placeholder) ? placeholder.Kind : (TemplatePlaceholderKind?)null), Has.All.EqualTo(TemplatePlaceholderKind.CONTENT));
    }

    [TestCase("agendaItem.actions", "agendaItem")]
    [TestCase("LineItem.Amount", "lineItem")]
    [TestCase("lineItems", null)]
    [TestCase("meeting.date", null)]
    [TestCase("date", null)]
    public void ACollectionComesFromThePrefixOfARowField(string name, string? expected)
    {
        Assert.That(PlaceholderCatalog.CollectionOf(name), Is.EqualTo(expected));
    }

    [Test]
    public void NamesAreFoundRegardlessOfLetterCase()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PlaceholderCatalog.TryFind("Meeting.Date", out var placeholder), Is.True);
            Assert.That(placeholder?.Name, Is.EqualTo("meeting.date"), "The catalog spells the name its own way.");
            Assert.That(PlaceholderCatalog.TryFind("meeting.datum", out _), Is.False);
        }
    }

    /// <summary>
    /// The places which templates of minutes, letters, and invoices need, as the first list of placeholders named them.
    /// </summary>
    [TestCase("toc", TemplatePlaceholderKind.GENERATED)]
    [TestCase("chapter.title", TemplatePlaceholderKind.GENERATED)]
    [TestCase("section.title", TemplatePlaceholderKind.GENERATED)]
    [TestCase("notes", TemplatePlaceholderKind.CONTENT)]
    [TestCase("meeting.participants", TemplatePlaceholderKind.LIST)]
    [TestCase("meeting.start", TemplatePlaceholderKind.TIME)]
    [TestCase("meeting.end", TemplatePlaceholderKind.TIME)]
    [TestCase("meeting.date", TemplatePlaceholderKind.DATE)]
    [TestCase("authors", TemplatePlaceholderKind.LIST)]
    [TestCase("meeting.minuteTaker", TemplatePlaceholderKind.TEXT)]
    [TestCase("recipient.address", TemplatePlaceholderKind.LINES)]
    [TestCase("sender.address", TemplatePlaceholderKind.LINES)]
    [TestCase("sender.email", TemplatePlaceholderKind.TEXT)]
    [TestCase("minutes.decisions", TemplatePlaceholderKind.CONTENT)]
    [TestCase("minutes.content", TemplatePlaceholderKind.CONTENT)]
    [TestCase("total.calculation", TemplatePlaceholderKind.CONTENT)]
    [TestCase("total.gross", TemplatePlaceholderKind.NUMBER)]
    [TestCase("total.net", TemplatePlaceholderKind.NUMBER)]
    [TestCase("lineItems", TemplatePlaceholderKind.CONTENT)]
    [TestCase("invoice.number", TemplatePlaceholderKind.TEXT)]
    [TestCase("quote.number", TemplatePlaceholderKind.TEXT)]
    [TestCase("payment.bankDetails", TemplatePlaceholderKind.LINES)]
    [TestCase("organization.taxNumber", TemplatePlaceholderKind.TEXT)]
    [TestCase("contact.details", TemplatePlaceholderKind.LINES)]
    [TestCase("report.number", TemplatePlaceholderKind.TEXT)]
    [TestCase("distributionList", TemplatePlaceholderKind.LIST)]
    [TestCase("reviewers", TemplatePlaceholderKind.LIST)]
    [TestCase("creator", TemplatePlaceholderKind.TEXT)]
    [TestCase("project.name", TemplatePlaceholderKind.TEXT)]
    [TestCase("project.acronym", TemplatePlaceholderKind.TEXT)]
    [TestCase("project.lead", TemplatePlaceholderKind.TEXT)]
    public void TheCatalogHasThePlacesOfCommonTemplates(string name, TemplatePlaceholderKind kind)
    {
        PlaceholderCatalog.TryFind(name, out var placeholder);
        Assert.That(placeholder?.Kind, Is.EqualTo(kind));
    }
}