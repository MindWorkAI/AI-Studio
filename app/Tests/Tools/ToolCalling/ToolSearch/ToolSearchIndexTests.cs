using System.Text;

using AIStudio.Settings;
using AIStudio.Tools.ToolCallingSystem;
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
        ["amortization_schedule"] = "Tilgungsplan",
        ["ask_about_attached_image"] = "Zu angehängtem Bild nachfragen",
        ["calculate"] = "Berechnen",
        ["check_mail_trust"] = "E-Mails auf Warnzeichen prüfen",
        ["compute_symbolically"] = "Symbolisch berechnen",
        ["count_mails"] = "E-Mails zählen",
        ["create_document"] = "Dokument erstellen",
        ["create_mail_folder"] = "E-Mail-Ordner anlegen",
        ["create_table"] = "Tabelle erstellen",
        ["delete_mails"] = "E-Mails löschen",
        ["depreciation_schedule"] = "Abschreibungsplan",
        ["describe_document_template"] = "Dokumentvorlage beschreiben",
        ["financial_mathematics"] = "Finanzmathematik",
        ["find_files"] = "Dateien finden",
        ["get_file_outline"] = "Gliederung einer Datei",
        ["linear_algebra"] = "Lineare Algebra",
        ["list_mail_folders"] = "E-Mail-Ordner auflisten",
        ["look_up_formula"] = "Formelbuch",
        ["mark_mails"] = "E-Mails markieren",
        ["move_mails"] = "E-Mails verschieben",
        ["read_file"] = "Datei lesen",
        ["read_image"] = "Bild lesen",
        ["read_mail"] = "E-Mails lesen",
        ["read_paper"] = "Paper lesen",
        ["read_result"] = "Gespeichertes Ergebnis lesen",
        ["read_web_page"] = "Webseite lesen",
        ["rename_mail_folder"] = "E-Mail-Ordner umbenennen",
        ["render_chart"] = "Diagramme",
        ["search_confluence"] = "Confluence durchsuchen",
        ["search_in_file"] = "In Datei suchen",
        ["search_literature"] = "Literatur suchen",
        ["search_mails"] = "E-Mails durchsuchen",
        ["semantic_search"] = "Semantische Suche",
        ["show_result"] = "Gespeichertes Ergebnis zeigen",
        ["transcribe_media"] = "Audio und Video transkribieren",
        ["web_search"] = "Websuche",
        ["write_file"] = "Datei schreiben",
    };

    /// <summary>
    /// What the app says about a tool in German, for the tools whose names alone do not hold the words people search for.
    /// </summary>
    private static readonly Dictionary<string, string> GERMAN_DESCRIPTIONS = new(StringComparer.Ordinal)
    {
        ["amortization_schedule"] = "Ermöglicht der KI, den Tilgungsplan eines Kredits zu berechnen, etwa einer Baufinanzierung, mit jeder Rate, ihren Zinsen und der Restschuld, auch mit Sondertilgungen. Sie erhalten den Plan als Tabelle unter der Antwort und können ihn als Excel-Datei speichern. Alles wird direkt auf Ihrem Rechner berechnet und geprüft.",
        ["check_mail_trust"] = "Ermöglicht der KI zu prüfen, ob eine E-Mail in Ihren Postfächern Warnzeichen für Betrug zeigt, etwa für Phishing. AI Studio untersucht den Absender, die Links und die Anhänge, und ein KI-Modell schätzt den Inhalt ein.",
        ["compute_symbolically"] = "Ermöglicht der KI, mit Formeln zu arbeiten: sie zu vereinfachen und zu faktorisieren, abzuleiten und zu integrieren, Grenzwerte zu berechnen, Gleichungen und Gleichungssysteme zu lösen und zu beweisen, dass zwei Formeln gleich sind. Jedes Ergebnis wird, wo möglich, geprüft, direkt auf Ihrem Rechner.",
        ["depreciation_schedule"] = "Ermöglicht der KI zu berechnen, wie ein Anlagegut an Wert verliert, etwa eine Maschine, ein Auto oder ein Gebäude: die lineare oder degressive Abschreibung (AfA) jedes Jahres und den Buchwert am Ende. Sie erhalten den Plan als Tabelle unter der Antwort und können ihn als Excel-Datei speichern. Alles wird direkt auf Ihrem Rechner berechnet und geprüft. Steuerliche Vorgaben werden nicht geprüft.",
        ["financial_mathematics"] = "Ermöglicht der KI, den Kapitalwert und den internen Zinsfuß einer Investition oder Finanzierung zu berechnen, auch für Zahlungen an beliebigen Tagen, den Zinssatz hinter gleich hohen Raten sowie den effektiven Jahreszins eines Kredits in der Europäischen Union (Effektivzins). Gibt es mehrere Zinssätze, erhält die KI alle. Alles wird direkt auf Ihrem Rechner berechnet und geprüft.",
        ["linear_algebra"] = "Ermöglicht der KI, mit Vektoren und Matrizen zu rechnen und lineare Gleichungssysteme zu lösen. Bei Vektoren berechnet sie Summen, Skalarprodukte, Kreuzprodukte, Längen, Abstände, Winkel und Projektionen; bei Matrizen Summen, Produkte, Potenzen, Determinanten, Inverse, Ränge, Eigenwerte und Eigenvektoren. Die Ergebnisse bleiben exakt und werden, wo möglich, geprüft, direkt auf Ihrem Rechner. Bei Messwerten und großen Matrizen erhält die KI Näherungswerte, etwa für eine Ausgleichsgerade oder für Singulärwerte, und erfährt, wie genau diese sind.",
        ["look_up_formula"] = "Ermöglicht der KI, Formeln nachzuschlagen, statt sie aus dem Gedächtnis zu nennen, etwa für den Kapitalwert oder die Rate eines Kredits. Zu jeder Formel gehören die Bedeutung ihrer Variablen, die Bedingungen, unter denen sie gilt, und ihre Quellen. Das Formelbuch ist Teil von AI Studio, es wird also nichts im Internet gesucht.",
        ["read_paper"] = "Liest den Volltext wissenschaftlicher Paper aus Datenbanken wie arXiv.",
        ["render_chart"] = "Ermöglicht der KI, Zahlen direkt in ihrer Antwort als Diagramm zu zeigen, etwa als Balkendiagramm, Liniendiagramm oder Kreisdiagramm, zusammen mit einer Datentabelle. Das Diagramm wird auf Ihrem Rechner erstellt.",
        ["search_literature"] = "Durchsucht Datenbanken mit wissenschaftlicher Literatur, etwa arXiv, nach Papern und anderen Veröffentlichungen.",
    };

    private ToolSearchIndex index = null!;

    [OneTimeSetUp]
    public void CreateIndex()
    {
        var collections = ToolsOfTheApp.CreateCollections();
        var tools = ToolsOfTheApp.CreateTools(new SettingsManager(NullLogger<SettingsManager>.Instance, null!), null!)
            .Select(tool => new RunnableTool(tool.GetDefinition(), tool))
            .Where(tool => tool.Definition.Activation is not ToolActivation.HARNESS);

        this.index = new ToolSearchIndex(tools.Select(tool =>
        {
            var collection = collections.FirstOrDefault(candidate => candidate.GetDefinition().ToolIds.Contains(tool.Definition.Id));
            var entry = ToolSearchEntry.Of(tool, collection is null ? null : new(collection.GetDefinition(), collection));
            return entry with
            {
                DisplayNames = [GERMAN_NAMES[tool.Definition.Id]],
                Descriptions = GERMAN_DESCRIPTIONS.TryGetValue(tool.Definition.Id, out var description) ? [..entry.Descriptions, description] : entry.Descriptions,
            };
        }));
    }

    [TestCase("search the web", "web_search")]
    [TestCase("current news on the internet", "web_search")]
    [TestCase("open a URL", "read_web_page")]
    [TestCase("how many unread emails", "count_mails")]
    [TestCase("is this mail phishing", "check_mail_trust")]
    [TestCase("check an email for fraud", "check_mail_trust")]
    [TestCase("can I trust this sender", "check_mail_trust")]
    [TestCase("suspicious mail", "check_mail_trust")]
    [TestCase("mark mails as read", "mark_mails")]
    [TestCase("flag an email", "mark_mails")]
    [TestCase("move mails into another folder", "move_mails")]
    [TestCase("delete mails", "delete_mails")]
    [TestCase("create a mail folder", "create_mail_folder")]
    [TestCase("create a folder in my mailbox", "create_mail_folder")]
    [TestCase("rename a mail folder", "rename_mail_folder")]
    [TestCase("give a folder another name", "rename_mail_folder")]
    [TestCase("list mail folders", "list_mail_folders")]
    [TestCase("which folders does my mailbox have", "list_mail_folders")]
    [TestCase("create an Excel spreadsheet", "create_table")]
    [TestCase("solve an equation", "compute_symbolically")]
    [TestCase("prove that two formulas are equal", "compute_symbolically")]
    [TestCase("prove an identity", "compute_symbolically")]
    [TestCase("solve a system of nonlinear equations", "compute_symbolically")]
    [TestCase("solve two equations for x and y", "compute_symbolically")]
    [TestCase("angle between two vectors", "linear_algebra")]
    [TestCase("dot product", "linear_algebra")]
    [TestCase("normalize a vector", "linear_algebra")]
    [TestCase("linear algebra", "linear_algebra")]
    [TestCase("determinant of a matrix", "linear_algebra")]
    [TestCase("invert a matrix", "linear_algebra")]
    [TestCase("multiply two matrices", "linear_algebra")]
    [TestCase("rank of a matrix", "linear_algebra")]
    [TestCase("eigenvalues", "linear_algebra")]
    [TestCase("find the eigenvectors of a matrix", "linear_algebra")]
    [TestCase("characteristic polynomial", "linear_algebra")]
    [TestCase("singular value decomposition", "linear_algebra")]
    [TestCase("SVD", "linear_algebra")]
    [TestCase("condition number of a matrix", "linear_algebra")]
    [TestCase("least squares", "linear_algebra")]
    [TestCase("linear regression", "linear_algebra")]
    [TestCase("solve a system of linear equations", "linear_algebra")]
    [TestCase("look up a formula", "look_up_formula")]
    [TestCase("formula for the net present value", "look_up_formula")]
    [TestCase("what does each variable of a formula mean", "look_up_formula")]
    [TestCase("internal rate of return", "financial_mathematics")]
    [TestCase("IRR of an investment", "financial_mathematics")]
    [TestCase("calculate the NPV", "financial_mathematics")]
    [TestCase("discount cash flows", "financial_mathematics")]
    [TestCase("XIRR", "financial_mathematics")]
    [TestCase("return of an investment", "financial_mathematics")]
    [TestCase("APR", "financial_mathematics")]
    [TestCase("annual percentage rate of a consumer credit", "financial_mathematics")]
    [TestCase("repayment schedule of a loan", "amortization_schedule")]
    [TestCase("amortization schedule", "amortization_schedule")]
    [TestCase("amortization table of a mortgage", "amortization_schedule")]
    [TestCase("extra payments on a mortgage", "amortization_schedule")]
    [TestCase("remaining balance of a loan", "amortization_schedule")]
    [TestCase("depreciation schedule", "depreciation_schedule")]
    [TestCase("depreciation of a machine", "depreciation_schedule")]
    [TestCase("straight-line depreciation", "depreciation_schedule")]
    [TestCase("declining balance", "depreciation_schedule")]
    [TestCase("book value of an asset", "depreciation_schedule")]
    [TestCase("transcribe an interview", "transcribe_media")]
    [TestCase("find files by name", "find_files")]
    [TestCase("look at a photo", "read_image")]
    [TestCase("internal wiki of the company", "search_confluence")]
    [TestCase("save source code to disk", "write_file")]
    [TestCase("draw a chart", "render_chart")]
    [TestCase("plot a graph", "render_chart")]
    [TestCase("bar chart of the sales", "render_chart")]
    [TestCase("pie chart", "render_chart")]
    [TestCase("visualize the numbers", "render_chart")]
    [TestCase("heatmap", "render_chart")]
    [TestCase("literature review on a topic", "search_literature")]
    [TestCase("read a paper", "read_paper")]
    [TestCase("full text of a scientific paper", "read_paper")]
    [TestCase("read arXiv PDF", "read_paper")]
    [TestCase("read the PDF file of a paper from its link", "read_paper")]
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
    [TestCase("system of equations", "compute_symbolically")]
    [TestCase("system of equations", "linear_algebra")]
    [TestCase("fit a line to data", "linear_algebra")]
    [TestCase("Gleichungssysteme lösen", "compute_symbolically")]
    [TestCase("Gleichungssysteme lösen", "linear_algebra")]
    [TestCase("monthly payment of a loan", "look_up_formula")]
    [TestCase("interest rate of a loan", "financial_mathematics")]
    [TestCase("interest rate of a lease", "financial_mathematics")]
    [TestCase("audio recording of a meeting", "transcribe_media")]
    [TestCase("Rang einer Matrix", "linear_algebra")]
    [TestCase("find scientific papers", "search_literature")]
    [TestCase("arXiv", "search_literature")]
    [TestCase("arXiv", "read_paper")]
    [TestCase("open an arXiv link", "read_paper")]
    [TestCase("PDF von arXiv lesen", "read_paper")]
    [TestCase("wissenschaftliche Paper", "search_literature")]
    public void TheRightToolIsAmongThoseFound(string query, string expectedToolId)
    {
        Assert.That(this.index.Search(query), Does.Contain(expectedToolId), "Several tools share these words, and a search loads all which fit about as well.");
    }

    /// <remarks>
    /// More mail tools fit such a word than a search finds, but those which change mails bring the search along.
    /// </remarks>
    [TestCase("Mailsuche", "search_mails")]
    public void TheRightToolGetsLoadedEvenWhenOthersFitBetter(string query, string expectedToolId)
    {
        var loadedToolIds = this.index.Search(query).SelectMany(toolId => ToolSelectionRules.GetToolsLoadedAlong(toolId).Prepend(toolId));

        Assert.That(loadedToolIds, Does.Contain(expectedToolId));
    }

    [TestCase("Websuche", "web_search")]
    [TestCase("E-Mails durchsuchen", "search_mails")]
    [TestCase("ungelesene Mails zählen", "count_mails")]
    [TestCase("Phishing erkennen", "check_mail_trust")]
    [TestCase("E-Mail prüfen", "check_mail_trust")]
    [TestCase("ist diese Mail ein Betrug", "check_mail_trust")]
    [TestCase("E-Mails markieren", "mark_mails")]
    [TestCase("Mails verschieben", "move_mails")]
    [TestCase("Mails löschen", "delete_mails")]
    [TestCase("Ordner im Postfach auflisten", "list_mail_folders")]
    [TestCase("Ordner im Postfach anlegen", "create_mail_folder")]
    [TestCase("Ordner umbenennen", "rename_mail_folder")]
    [TestCase("eine Tabelle erstellen", "create_table")]
    [TestCase("Webseiten lesen", "read_web_page")]
    [TestCase("Dokumente erstellen", "create_document")]
    [TestCase("Dateien finden", "find_files")]
    [TestCase("ein Bild auf meinem Rechner lesen", "read_image")]
    [TestCase("ein Diagramm erstellen", "render_chart")]
    [TestCase("Zahlen als Balkendiagramm zeigen", "render_chart")]
    [TestCase("Liniendiagramm der Umsätze", "render_chart")]
    [TestCase("Kreisdiagramme", "render_chart")]
    [TestCase("beweisen, dass zwei Formeln gleich sind", "compute_symbolically")]
    [TestCase("eine Identität beweisen", "compute_symbolically")]
    [TestCase("Skalarprodukt", "linear_algebra")]
    [TestCase("Winkel zwischen zwei Vektoren", "linear_algebra")]
    [TestCase("Länge eines Vektors", "linear_algebra")]
    [TestCase("Determinante", "linear_algebra")]
    [TestCase("inverse Matrix", "linear_algebra")]
    [TestCase("Matrizen multiplizieren", "linear_algebra")]
    [TestCase("Gleichungssystem", "compute_symbolically")]
    [TestCase("ein lineares Gleichungssystem lösen", "linear_algebra")]
    [TestCase("Eigenwerte", "linear_algebra")]
    [TestCase("wissenschaftliche Literatur suchen", "search_literature")]
    [TestCase("ein Paper lesen", "read_paper")]
    [TestCase("Volltext eines Papers", "read_paper")]
    [TestCase("PDF eines Papers von arXiv lesen", "read_paper")]
    [TestCase("Eigenvektoren einer Matrix", "linear_algebra")]
    [TestCase("Singulärwerte", "linear_algebra")]
    [TestCase("Ausgleichsgerade", "linear_algebra")]
    [TestCase("Ausgleichsgerade durch Messwerte", "linear_algebra")]
    [TestCase("nichtlineares Gleichungssystem", "compute_symbolically")]
    [TestCase("Formelbuch", "look_up_formula")]
    [TestCase("eine Formel nachschlagen", "look_up_formula")]
    [TestCase("Formel für den Kapitalwert", "look_up_formula")]
    [TestCase("Kreditrate", "look_up_formula")]
    [TestCase("interner Zinsfuß", "financial_mathematics")]
    [TestCase("interner Zinsfuss", "financial_mathematics")]
    [TestCase("Kapitalwert einer Investition", "financial_mathematics")]
    [TestCase("Finanzmathematik", "financial_mathematics")]
    [TestCase("Zinssatz", "financial_mathematics")]
    [TestCase("Tilgungsplan", "amortization_schedule")]
    [TestCase("Tilgungsplan für eine Baufinanzierung", "amortization_schedule")]
    [TestCase("Sondertilgung", "amortization_schedule")]
    [TestCase("Restschuld eines Kredits", "amortization_schedule")]
    [TestCase("Abschreibungsplan", "depreciation_schedule")]
    [TestCase("Abschreibung einer Maschine", "depreciation_schedule")]
    [TestCase("lineare Abschreibung", "depreciation_schedule")]
    [TestCase("degressive Abschreibung", "depreciation_schedule")]
    [TestCase("AfA", "depreciation_schedule")]
    [TestCase("Buchwert", "depreciation_schedule")]
    [TestCase("Effektivzins", "financial_mathematics")]
    [TestCase("effektiver Jahreszins eines Kredits", "financial_mathematics")]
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
}