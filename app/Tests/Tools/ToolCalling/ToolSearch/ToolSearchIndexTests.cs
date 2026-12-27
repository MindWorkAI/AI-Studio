using System.Text;
using System.Text.Json;

using AIStudio.Settings;
using AIStudio.Tools.ToolCallingSystem.ToolSearch;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling.ToolSearch;

/// <summary>
/// Checks which tools a query finds, with what the tools of the app really say about themselves.
/// </summary>
[TestFixture]
public sealed class ToolSearchIndexTests
{
    /// <summary>
    /// What the app calls its tools in German.
    /// </summary>
    private static readonly Dictionary<string, string> GERMAN_NAMES = new(StringComparer.Ordinal)
    {
        ["ask_about_attached_image"] = "Zu angehängtem Bild nachfragen",
        ["calculate"] = "Berechnen",
        ["compute_symbolically"] = "Symbolisch berechnen",
        ["count_mails"] = "E-Mails zählen",
        ["create_document"] = "Dokument erstellen",
        ["create_table"] = "Tabelle erstellen",
        ["describe_document_template"] = "Dokumentvorlage beschreiben",
        ["find_files"] = "Dateien finden",
        ["get_file_outline"] = "Gliederung einer Datei",
        ["read_file"] = "Datei lesen",
        ["read_image"] = "Bild lesen",
        ["read_mail"] = "E-Mails lesen",
        ["read_web_page"] = "Webseite lesen",
        ["search_confluence"] = "Confluence durchsuchen",
        ["search_in_file"] = "In Datei suchen",
        ["search_mails"] = "E-Mails durchsuchen",
        ["semantic_search"] = "Semantische Suche",
        ["transcribe_media"] = "Audio und Video transkribieren",
        ["web_search"] = "Websuche",
        ["write_file"] = "Datei schreiben",
    };

    private ToolSearchIndex index = null!;

    [OneTimeSetUp]
    public void CreateIndex()
    {
        var collections = ToolsOfTheApp.CreateCollections();
        this.index = new ToolSearchIndex(ToolsOfTheApp.CreateTools(new SettingsManager(NullLogger<SettingsManager>.Instance, null!), null!).Select(tool =>
        {
            var definition = tool.GetDefinition();
            var collection = collections.FirstOrDefault(candidate => candidate.GetDefinition().ToolIds.Contains(definition.Id));
            return new ToolSearchEntry
            {
                ToolId = definition.Id,
                FunctionName = definition.Function.Name,
                DisplayNames = [GERMAN_NAMES[definition.Id]],
                Descriptions = [definition.Function.DescriptionForLLM, tool.GetDescription(), ..ParameterNames(definition.Function.Parameters)],
                CollectionTexts = collection is null ? [] : [collection.GetDisplayName(), collection.GetDescription(), collection.GetDefinition().DescriptionForLLM],
            };
        }));
    }

    [TestCase("search the web", "web_search")]
    [TestCase("current news on the internet", "web_search")]
    [TestCase("open a URL", "read_web_page")]
    [TestCase("how many unread emails", "count_mails")]
    [TestCase("create an Excel spreadsheet", "create_table")]
    [TestCase("solve an equation", "compute_symbolically")]
    [TestCase("transcribe an interview", "transcribe_media")]
    [TestCase("find files by name", "find_files")]
    [TestCase("look at a photo", "read_image")]
    [TestCase("internal wiki of the company", "search_confluence")]
    [TestCase("save source code to disk", "write_file")]
    public void TheBestToolForAnEnglishQueryComesFirst(string query, string expectedToolId)
    {
        Assert.That(this.index.Search(query).FirstOrDefault(), Is.EqualTo(expectedToolId), string.Join(", ", this.index.Search(query)));
    }

    [TestCase("find mails from a colleague", "search_mails")]
    [TestCase("write a Word document", "create_document")]
    [TestCase("derivative of a formula", "compute_symbolically")]
    [TestCase("read a PDF", "read_file")]
    [TestCase("export data to CSV", "create_table")]
    [TestCase("integrate a function", "compute_symbolically")]
    [TestCase("audio recording of a meeting", "transcribe_media")]
    [TestCase("Mailsuche", "search_mails")]
    public void TheRightToolIsAmongThoseFound(string query, string expectedToolId)
    {
        Assert.That(this.index.Search(query), Does.Contain(expectedToolId), "Several tools share these words, and a search loads all which fit about as well.");
    }

    [TestCase("Websuche", "web_search")]
    [TestCase("E-Mails durchsuchen", "search_mails")]
    [TestCase("ungelesene Mails zählen", "count_mails")]
    [TestCase("eine Tabelle erstellen", "create_table")]
    [TestCase("Webseiten lesen", "read_web_page")]
    [TestCase("Dokumente erstellen", "create_document")]
    [TestCase("Dateien finden", "find_files")]
    [TestCase("ein Bild auf meinem Rechner lesen", "read_image")]
    public void TheBestToolForAGermanQueryComesFirst(string query, string expectedToolId)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(this.index.Search(query).FirstOrDefault(), Is.EqualTo(expectedToolId), string.Join(", ", this.index.Search(query)));
            Assert.That(this.index.Search(query.Normalize(NormalizationForm.FormD)), Is.EqualTo(this.index.Search(query)), "An umlaut may arrive as a letter and a mark.");
        }
    }

    [TestCase("read_file", "read_file")]
    [TestCase("calculate", "calculate")]
    [TestCase("Read_File", "read_file")]
    [TestCase("`web_search` and `read_web_page`", "web_search", "read_web_page")]
    [TestCase("read_mail, calculate", "read_mail", "calculate")]
    [TestCase("write_file write_file", "write_file")]
    [TestCase("Please load create_table so that I can save the numbers", "create_table")]
    [TestCase("find_files read_file read_image search_in_file get_file_outline transcribe_media", "find_files", "read_file", "read_image", "search_in_file", "get_file_outline", "transcribe_media")]
    public void AQueryWhichNamesToolsFindsExactlyThese(string query, params string[] expectedToolIds)
    {
        Assert.That(this.index.Search(query), Is.EqualTo(expectedToolIds));
    }

    [Test]
    public void AnOrdinaryWordWithinASentenceNamesNoTool()
    {
        Assert.That(this.index.Search("calculate the derivative of a function"), Does.Contain("compute_symbolically"), "Calculate cannot differentiate.");
    }

    [Test]
    public void ASearchFindsFiveToolsAtMost()
    {
        Assert.That(this.index.Search("file files folder path read write search"), Has.Count.LessThanOrEqualTo(ToolSearchIndex.MAX_HITS).And.Count.GreaterThan(1));
    }

    [TestCase("")]
    [TestCase("the and of")]
    [TestCase("xylophone")]
    [TestCase("???")]
    public void AQueryWhichFitsNoToolFindsNone(string query)
    {
        Assert.That(this.index.Search(query), Is.Empty);
    }

    [Test]
    public void AClearlyWeakerToolIsLeftOut()
    {
        Assert.That(this.index.Search("confluence"), Is.EqualTo(new[] { "search_confluence" }), "Every further tool costs context which nobody asked for.");
    }

    [Test]
    public void AnIndexWithoutToolsFindsNone()
    {
        Assert.That(new ToolSearchIndex([]).Search("read_file"), Is.Empty);
    }

    private static IEnumerable<string> ParameterNames(JsonElement parameters) => parameters.TryGetProperty("properties", out var properties) ? properties.EnumerateObject().Select(property => property.Name) : [];
}