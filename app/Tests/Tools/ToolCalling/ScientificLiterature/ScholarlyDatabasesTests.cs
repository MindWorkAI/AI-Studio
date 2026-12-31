using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.ScientificLiterature;

namespace AIStudio.Tests.Tools.ToolCalling.ScientificLiterature;

/// <summary>
/// Checks the settings which the tools for scientific literature share, and which database they ask.
/// </summary>
[TestFixture]
public sealed class ScholarlyDatabasesTests
{
    private const string USE_SETTING = "paperbase.enabled";

    private static readonly Dictionary<string, string> NO_SETTINGS = [];

    private readonly ScholarlyDatabases databases = new([new FakeLiteratureDatabase()]);

    [Test]
    public void ADatabaseWorksWithoutAnySetup()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.databases.FindSearch(NO_SETTINGS), Is.Not.Null);
            Assert.That(this.databases.Validate(NO_SETTINGS), Is.Null);
            Assert.That(this.databases.GetDefaultValue(USE_SETTING), Is.EqualTo("ON"));
        }
    }

    [Test]
    public void ADatabaseWhichIsSwitchedOffIsNotAsked()
    {
        var settings = Settings(USE_SETTING, "OFF");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.databases.FindSearch(settings), Is.Null);
            Assert.That(this.databases.Validate(settings)?.IsConfigured, Is.False, "Without any database, the tools are of no use.");
        }
    }

    [Test]
    public void AMisspelledValueSwitchesTheDatabaseOffAndIsNamed()
    {
        var settings = Settings(USE_SETTING, "NO");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.databases.FindSearch(settings), Is.Null, "Whoever wrote it may have meant to switch the database off.");
            Assert.That(this.databases.Validate(settings)?.Message, Does.Contain("'NO'").And.Contain($"'{USE_SETTING}'"));
        }
    }

    [TestCase(null, 10)]
    [TestCase("5", 5)]
    [TestCase("20", 20)]
    [TestCase("500", 20)]
    [TestCase("many", 10)]
    public void TheNumberOfResultsHasALimit(string? value, int expected)
    {
        Assert.That(ScholarlyDatabases.ReadMaxResults(value is null ? NO_SETTINGS : Settings(ScholarlyDatabases.MAX_RESULTS_SETTING, value)), Is.EqualTo(expected));
    }

    [TestCase("20", true)]
    [TestCase("21", false)]
    [TestCase("many", false)]
    public void ANumberOfResultsBeyondTheLimitIsNamed(string value, bool isValid)
    {
        Assert.That(this.databases.Validate(Settings(ScholarlyDatabases.MAX_RESULTS_SETTING, value)) is null, Is.EqualTo(isValid));
    }

    [TestCase(null, false, true)]
    [TestCase("OFF", false, true)]
    [TestCase("ON", true, true)]
    [TestCase("YES", false, false)]
    public void PapersAreAttachedOnlyWhenSomebodyWantsThat(string? value, bool isAttached, bool isValid)
    {
        var settings = value is null ? NO_SETTINGS : Settings(ScholarlyDatabases.ATTACH_PAPERS_SETTING, value);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ScholarlyDatabases.AttachesPapers(settings), Is.EqualTo(isAttached));
            Assert.That(this.databases.Validate(settings) is null, Is.EqualTo(isValid));
            Assert.That(this.databases.GetDefaultValue(ScholarlyDatabases.ATTACH_PAPERS_SETTING), Is.EqualTo("OFF"));
        }
    }

    [Test]
    public void ASearchReturnsNoMoreThanALaterMessageCanName()
    {
        Assert.That(ScholarlyDatabases.MAX_RESULTS, Is.LessThanOrEqualTo(ToolCallHistoryNote.MAX_SOURCES), "The model finds an earlier publication again only by its address in the note.");
    }

    [Test]
    public void EachDatabaseHasAGroupOfItsOwn()
    {
        var schema = this.databases.AddSettings(ToolSettingsSchemaBuilder.Create()).Build();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema.Properties.Keys, Is.EquivalentTo(new[] { ScholarlyDatabases.MAX_RESULTS_SETTING, ScholarlyDatabases.ATTACH_PAPERS_SETTING, USE_SETTING }));
            Assert.That(schema.Properties[USE_SETTING].Group, Is.EqualTo("paperbase"));
            Assert.That(schema.Properties[ScholarlyDatabases.MAX_RESULTS_SETTING].Group, Is.Empty);
            Assert.That(this.databases.GetGroupLabel("paperbase"), Is.EqualTo("PaperBase"));
            Assert.That(this.databases.GetGroupLabel(string.Empty), Is.Empty);
            Assert.That(this.databases.GetGroupLinks("paperbase"), Has.Count.EqualTo(1));
            Assert.That(this.databases.GetGroupLinks(string.Empty), Is.Empty);
            Assert.That(this.databases.GetLabel(USE_SETTING), Is.EqualTo("Use of PaperBase"));
            Assert.That(this.databases.GetDescription(USE_SETTING), Is.EqualTo("A database for tests."));
        }
    }

    private static Dictionary<string, string> Settings(string name, string value) => new(StringComparer.Ordinal) { [name] = value };
}