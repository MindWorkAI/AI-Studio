using AIStudio.Tools.TemplatePlaceholders;

namespace AIStudio.Tests.Tools.TemplatePlaceholders;

/// <summary>
/// Checks the help which shows users the catalog of placeholders: it lists each placeholder once, its rows group
/// placeholders of one kind, its examples use only known placeholders, and its search finds rows by name and by
/// description.
/// </summary>
[TestFixture]
public sealed class PlaceholderHelpTests
{
    [Test]
    public void TheHelpNamesNoPlaceholderOutsideTheCatalog()
    {
        Assert.That(() => PlaceholderHelp.Areas(), Throws.Nothing);
    }

    [Test]
    public void EveryPlaceholderOfTheCatalogStandsInExactlyOneRow()
    {
        var shown = PlaceholderHelp.Areas().SelectMany(area => area.Rows).SelectMany(row => row.Placeholders).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shown.GroupBy(placeholder => placeholder.Name).Where(group => group.Count() > 1).Select(group => group.Key), Is.Empty, "No placeholder stands in two rows.");
            Assert.That(PlaceholderCatalog.CATALOG.Except(shown).Select(placeholder => placeholder.Name), Is.Empty, "Every placeholder of the catalog has its row.");
        }
    }

    [Test]
    public void ThePlaceholdersOfARowShareTheirKindAndTheirTableRow()
    {
        var mixed = PlaceholderHelp.Areas()
            .SelectMany(area => area.Rows)
            .Where(row => row.Placeholders.Any(placeholder => placeholder.Kind != row.Kind || PlaceholderCatalog.CollectionOf(placeholder.Name) != PlaceholderCatalog.CollectionOf(row.Placeholders[0].Name)))
            .Select(row => string.Join(", ", row.Placeholders.Select(placeholder => placeholder.Name)));

        Assert.That(mixed, Is.Empty);
    }

    [Test]
    public void EveryAreaRowAndExampleSaysSomething()
    {
        var areas = PlaceholderHelp.Areas();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(areas.Where(area => string.IsNullOrWhiteSpace(area.Title) || area.Rows.Count is 0), Is.Empty);
            Assert.That(areas.SelectMany(area => area.Rows).Where(row => string.IsNullOrWhiteSpace(row.Description) || row.Placeholders.Count is 0), Is.Empty);
            Assert.That(PlaceholderHelp.Examples().Where(example => string.IsNullOrWhiteSpace(example.Explanation)), Is.Empty);
        }
    }

    [Test]
    public void TheExamplesShowOnlyPlaceholdersOfTheCatalog()
    {
        var examples = PlaceholderHelp.Examples();
        var unknown = examples
            .SelectMany(example => PlaceholderMarkers.Find(example.Code).Concat(PlaceholderMarkers.Find(example.Explanation)))
            .Where(marker => marker.Placeholder is null)
            .Select(marker => marker.Name);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unknown, Is.Empty);
            Assert.That(examples.Where(example => PlaceholderMarkers.Find(example.Code).Count is 0).Select(example => example.Code), Is.Empty, "Every example shows at least one placeholder.");
        }
    }

    [Test]
    public void EveryKindHasANameAndADescriptionOfItsOwn()
    {
        var kinds = Enum.GetValues<TemplatePlaceholderKind>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(kinds.Select(kind => kind.Name), Is.Unique.And.None.Empty);
            Assert.That(kinds.Select(kind => kind.Description), Is.Unique.And.None.Empty);
        }
    }

    [TestCase("{{ Meeting.Date }}", new[] { "meeting.date" }, TestName = "A marker as a template writes it")]
    [TestCase("meeting.DAT", new[] { "meeting.date" }, TestName = "A part of a name in any letter case")]
    [TestCase("routing number", new[] { "payment.routingCode" }, TestName = "Words of a description")]
    [TestCase("Bankleitzahl", new[] { "payment.routingCode" }, TestName = "A code of a country in a description")]
    public void TheSearchFindsARowByItsNamesOrItsDescription(string search, string[] names)
    {
        var found = PlaceholderHelp.Filter(PlaceholderHelp.Areas(), search).SelectMany(area => area.Rows).SelectMany(row => row.Placeholders).Select(placeholder => placeholder.Name);
        Assert.That(found, Is.EqualTo(names));
    }

    [Test]
    public void TheSearchFindsAnAreaByItsTitleAndLeavesOutAreasWithoutAMatch()
    {
        var areas = PlaceholderHelp.Areas();
        var medicine = areas.Single(area => area.Rows.Any(row => row.Placeholders.Any(placeholder => placeholder.Name is "patient.name")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PlaceholderHelp.Filter(areas, medicine.Title.ToUpperInvariant()), Is.EqualTo(new[] { medicine }), "An area whose title matches shows all its rows.");
            Assert.That(PlaceholderHelp.Filter(areas, "  "), Is.SameAs(areas), "An empty search shows everything.");
            Assert.That(PlaceholderHelp.Filter(areas, "ä ß € é ø ş ł ж 日本 한"), Is.Empty);
            Assert.That(PlaceholderHelp.Filter(areas, "{{ }}"), Is.SameAs(areas), "Braces alone search for nothing.");
        }
    }
}