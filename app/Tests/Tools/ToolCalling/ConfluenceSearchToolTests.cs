using System.Web;

using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.WebSearch;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks the parts of the Confluence search which decide where a request may go and what it asks.
/// </summary>
/// <remarks>
/// The model supplies nothing but words, and everything around them comes from here: the wiki
/// address a search may use, the CQL the words end up in, which redirects stay within the wiki,
/// and when an answer is the login page rather than a search. A mistake in any of them sends the
/// user's query or sign-in somewhere else, or lets a model change what is searched. The request
/// itself needs a real Confluence and is left to a manual test.
/// </remarks>
[TestFixture]
public sealed class ConfluenceSearchToolTests
{
    private const string BASE_URL = "https://wiki.example.org/confluence/";

    private static readonly Uri WIKI = new(BASE_URL);

    [TestCase("https://wiki.example.org/confluence", "https://wiki.example.org/confluence/")]
    [TestCase("https://wiki.example.org/confluence/", "https://wiki.example.org/confluence/")]
    [TestCase("  https://wiki.example.org/confluence//  ", "https://wiki.example.org/confluence/")]
    [TestCase("https://wiki.example.org", "https://wiki.example.org/")]
    public void ABaseUrlEndsWithExactlyOneSlash(string value, string expected)
    {
        Assert.That(ParseBaseUrl(value).AbsoluteUri, Is.EqualTo(expected), "Without the slash, resolving the search page against the base URL would replace its last segment, and with more than one, no page of the wiki would count as within it.");
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("wiki.example.org/confluence/")]
    [TestCase("http://wiki.example.org/confluence/")]
    [TestCase("https://user:secret@wiki.example.org/confluence/")]
    [TestCase("https://wiki.example.org/confluence/?os_authType=basic")]
    [TestCase("https://wiki.example.org/confluence/#search")]
    public void ABaseUrlWhichIsNotAPlainHttpsAddressIsRefused(string? value)
    {
        Assert.That(ConfluenceSearchTool.TryParseBaseUrl(value, out var baseUrl), Is.False, "Plain HTTP would expose the sign-in, credentials in the address would travel with every request, and a query or fragment has no place in the root of a wiki.");
        Assert.That(baseUrl, Is.Null);
    }

    [Test]
    public void TheSearchGoesToTheSearchPageOfTheWiki()
    {
        var searchUrl = ConfluenceSearchTool.BuildSearchUrl(ParseBaseUrl("https://wiki.example.org/confluence"), "release plan", null);
        var parameters = HttpUtility.ParseQueryString(searchUrl.Query);

        Assert.That(searchUrl.GetLeftPart(UriPartial.Path), Is.EqualTo("https://wiki.example.org/confluence/dosearchsite.action"), "The search page lies below the context path of the wiki, even when the configured address lacks the final slash.");
        Assert.That(parameters["cql"], Is.EqualTo("siteSearch ~ \"release plan\""), "The search box of the wiki sends the same field, so the tool finds the pages the user would find there.");
        Assert.That(parameters["queryString"], Is.EqualTo("release plan"), "Confluence shows these words in its search field, so the page reads like a search the user made.");
        Assert.That(ConfluenceSearchTool.IsWithinWiki(WIKI, searchUrl), Is.True);
    }

    [TestCase(@"plan"" or space = ""HR", @"siteSearch ~ ""plan\"" or space = \""HR""")]
    [TestCase(@"C:\temp\", @"siteSearch ~ ""C:\\temp\\""")]
    [TestCase(@"plan\"" or space = \""HR", @"siteSearch ~ ""plan\\\"" or space = \\\""HR""")]
    public void TheQueryCannotLeaveItsCqlString(string query, string expectedCql)
    {
        //
        // The words land inside a quoted CQL string. Were a quote to end it, or a trailing backslash
        // to turn the closing quote into a literal one, a model could append conditions of its own,
        // such as one which widens the search to spaces the user never asked for:
        //
        Assert.That(Cql(ConfluenceSearchTool.BuildSearchUrl(WIKI, query, null)), Is.EqualTo(expectedCql), "Backslashes are escaped first and quotes second, so neither can end the string.");
    }

    [Test]
    public void ASpaceKeyRestrictsTheSearchToThatSpace()
    {
        Assert.That(Cql(ConfluenceSearchTool.BuildSearchUrl(WIKI, "release plan", "DEV")), Is.EqualTo("siteSearch ~ \"release plan\" and space=\"DEV\""));
    }

    [Test]
    public void ASpaceKeyCannotLeaveItsCqlStringEither()
    {
        Assert.That(Cql(ConfluenceSearchTool.BuildSearchUrl(WIKI, "release plan", @"DEV"" or space = ""HR")), Is.EqualTo(@"siteSearch ~ ""release plan"" and space=""DEV\"" or space = \""HR"""), "The space key comes from the model as well, so it gets the same escaping as the words.");
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void WithoutASpaceKeyTheWholeWikiIsSearched(string? spaceKey)
    {
        Assert.That(Cql(ConfluenceSearchTool.BuildSearchUrl(WIKI, "release plan", spaceKey)), Is.EqualTo("siteSearch ~ \"release plan\""), "An empty space key would otherwise ask for a space which does not exist and find nothing.");
    }

    [Test]
    public void TheQueryStaysInsideItsParameters()
    {
        // Characters which mean something in a URL must neither end a parameter, start a fragment, nor change the path:
        const string QUERY = "R&D #1 ../../admin?x=1";
        var searchUrl = ConfluenceSearchTool.BuildSearchUrl(WIKI, QUERY, null);
        var parameters = HttpUtility.ParseQueryString(searchUrl.Query);

        Assert.That(searchUrl.AbsolutePath, Is.EqualTo("/confluence/dosearchsite.action"));
        Assert.That(searchUrl.Fragment, Is.Empty);
        Assert.That(parameters.AllKeys, Is.EquivalentTo(new[] { "cql", "queryString" }), "No word of the query may become a parameter of its own.");
        Assert.That(parameters["queryString"], Is.EqualTo(QUERY));
    }

    [TestCase("https://wiki.example.org/confluence/dosearchsite.action?cql=x")]
    [TestCase("https://wiki.example.org/confluence/display/DEV/Release+Plan")]
    [TestCase("https://WIKI.example.org:443/confluence/pages/viewpage.action?pageId=1")]
    [TestCase("https://wiki.example.org./confluence/display/DEV/")]
    public void AnAddressBelowTheBaseUrlIsWithinTheWiki(string url)
    {
        Assert.That(ConfluenceSearchTool.IsWithinWiki(WIKI, new Uri(url)), Is.True, "The case of the host, the default port written out, and a trailing dot all name the same wiki.");
    }

    [TestCase("https://wiki.example.org/confluence-evil/dosearchsite.action")]
    [TestCase("https://wiki.example.org/confluence/../admin/")]
    [TestCase("https://wiki.example.org/")]
    [TestCase("https://wiki.example.org:8443/confluence/")]
    [TestCase("http://wiki.example.org/confluence/")]
    [TestCase("https://wiki.example.org.evil.example/confluence/")]
    [TestCase("https://id.atlassian.com/login")]
    public void AnAddressOutsideTheBaseUrlIsNotWithinTheWiki(string url)
    {
        Assert.That(ConfluenceSearchTool.IsWithinWiki(WIKI, new Uri(url)), Is.False, "A neighbouring path, a path which climbs out, another port, plain HTTP, or another host is not the configured wiki, however similar it looks.");
    }

    [TestCase("https://wiki.example.org/confluence/login.action")]
    [TestCase("https://wiki.example.org/confluence/login.action?os_destination=%2Fdosearchsite.action%3Fcql%3Dx")]
    [TestCase("https://wiki.example.org/confluence/LOGIN.ACTION")]
    [TestCase("https://wiki.example.org/confluence/signin?os_destination=%2Fdosearchsite.action")]
    public void TheLoginPageIsRecognized(string url)
    {
        Assert.That(ConfluenceSearchTool.IsLoginPage(new Uri(url)), Is.True, "Confluence answers a search without a valid session with its login page, or with another page that carries the search as the destination to return to.");
    }

    [Test]
    public void ASearchForTheWordsOfTheLoginPageIsNoLoginPage()
    {
        var searchUrl = ConfluenceSearchTool.BuildSearchUrl(WIKI, "login.action os_destination=", null);

        Assert.That(ConfluenceSearchTool.IsLoginPage(searchUrl), Is.False, "Somebody looking up the login page in the wiki gets search results, not a message saying that the sign-in failed.");
    }

    [Test]
    public void TheInstructionsPointToTheAttachmentsOfTheWiki()
    {
        var instructions = ConfluenceSearchTool.BuildSystemPromptInstructions(endsWebSearch: false);
        Assert.That(instructions, Does.Contain("/download/attachments/").And.Contain("`read_web_page`"), "Guidelines, templates, and slides often lie in attachments, which the model would otherwise leave unread.");
    }

    [Test]
    public void AnAttachmentIsWithinTheWiki()
    {
        // Which makes it an internal document Read Web Page may open with its default setting:
        Assert.That(ConfluenceSearchTool.IsWithinWiki(WIKI, new Uri("https://wiki.example.org/confluence/download/attachments/42/Travel%20guideline.pdf?version=1&api=v2")), Is.True);
    }

    [Test]
    public void TheResultLinksAreFoundInTheOrderOfTheSearchPage()
    {
        const string HTML = """
            <html><body>
              <nav><a href="/confluence/display/HELP/Navigation">Help</a></nav>
              <ol class="search-results cql">
                <li class="search-result"><h3><a class="search-result-link visitable" href="/confluence/display/HR/Travel+Policy">Travel Policy</a></h3></li>
                <li class="search-result"><h3><a class="search-result-link visitable" href="https://wiki.example.org/confluence/download/attachments/42/Travel%20form.pdf">Travel form.pdf</a></h3></li>
                <li class="search-result"><h3><a class="search-result-link" href="/confluence/display/HR/Travel+Policy">Travel Policy</a></h3></li>
                <li class="search-result"><h3><a class="search-result-link" href="https://elsewhere.example.com/page">Elsewhere</a></h3></li>
              </ol>
            </body></html>
            """;

        var hits = ConfluenceSearchTool.FindHitUrls(HTML, WIKI, new Uri("https://wiki.example.org/confluence/dosearchsite.action?cql=x"));

        Assert.That(hits.Select(hit => hit.AbsoluteUri), Is.EqualTo(new[]
        {
            "https://wiki.example.org/confluence/display/HR/Travel+Policy",
            "https://wiki.example.org/confluence/download/attachments/42/Travel%20form.pdf",
        }), "Only result links count, each once, and only those within the wiki; the navigation is no result.");
    }

    [Test]
    public void WithoutMarkedLinksTheFirstLinkOfEachResultCounts()
    {
        const string HTML = """<div class="search-result"><a href="/confluence/pages/viewpage.action?pageId=7">Budget</a><a href="/confluence/display/~someone">Author</a></div>""";

        var hits = ConfluenceSearchTool.FindHitUrls(HTML, WIKI, WIKI);

        Assert.That(hits.Select(hit => hit.AbsoluteUri), Is.EqualTo(new[] { "https://wiki.example.org/confluence/pages/viewpage.action?pageId=7" }));
    }

    [Test]
    public void ASearchPageWithoutResultsHasNoHits()
    {
        Assert.That(ConfluenceSearchTool.FindHitUrls("<html><body><p>No results</p><a href=\"/confluence/display/HELP\">Help</a></body></html>", WIKI, WIKI), Is.Empty);
    }

    [TestCase("/confluence/spaces/HR/pages/42/Travel+Policy?preview=%2F42%2F1001%2FTravel%20form.pdf")]
    [TestCase("/confluence/spaces/HR/pages/42/Travel+Policy?preview=/42/1001/Travel+form.pdf")]
    [TestCase("/confluence/display/HR/Travel+Policy?preview=%2F42%2F1001%2FTravel+form.pdf")]
    [TestCase("/confluence/pages/viewpage.action?pageId=42&amp;preview=%2F42%2F1001%2FTravel%20form.pdf")]
    public void AnAttachmentIsReadFromItsDownloadInsteadOfItsPage(string href)
    {
        var html = $"""<li class="search-result"><a class="search-result-link" href="{href}">Travel form.pdf</a></li>""";

        var hits = ConfluenceSearchTool.FindHitUrls(html, WIKI, WIKI);

        Assert.That(hits.Select(hit => hit.AbsoluteUri), Is.EqualTo(new[] { "https://wiki.example.org/confluence/download/attachments/42/Travel%20form.pdf?api=v2" }), "The page around the preview holds none of the text of the attachment.");
    }

    [Test]
    public void TheDownloadOfAnAttachmentLiesBelowAWikiAtTheRootOfItsHost()
    {
        var wiki = ParseBaseUrl("https://wiki.example.org");
        var preview = new Uri("https://wiki.example.org/spaces/HR/pages/42/Travel+Policy?preview=%2F42%2F1001%2FTravel%20form.pdf");

        Assert.That(ConfluenceSearchTool.FindAttachmentDownload(wiki, preview)?.AbsoluteUri, Is.EqualTo("https://wiki.example.org/download/attachments/42/Travel%20form.pdf?api=v2"));
    }

    [TestCase("Reise ä ß € é ø ş ł ж 日本 한.pdf")]
    [TestCase("Reise ä.pdf")]
    [TestCase("Plan 100% + Budget #2 & more.xlsx")]
    public void TheNameOfAnAttachmentReachesItsDownloadUnchanged(string fileName)
    {
        var preview = new Uri($"https://wiki.example.org/confluence/display/HR/Travel+Policy?preview={Uri.EscapeDataString($"/42/1001/{fileName}")}");

        var download = ConfluenceSearchTool.FindAttachmentDownload(WIKI, preview);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(download, Is.Not.Null);
            Assert.That(download!.AbsolutePath, Does.StartWith("/confluence/download/attachments/42/"));
            Assert.That(Uri.UnescapeDataString(download.AbsolutePath["/confluence/download/attachments/42/".Length..]), Is.EqualTo(fileName), "Confluence finds the file by the name it stored, a decomposed ä included.");
            Assert.That(download.Query, Is.EqualTo("?api=v2"), "A character of the name never starts a parameter or a fragment.");
        }
    }

    [TestCase("preview=%2F42%2Fabc%2FTravel%20form.pdf", Description = "An attachment ID which is no number")]
    [TestCase("preview=%2F-42%2F1001%2FTravel%20form.pdf", Description = "A page ID with a sign")]
    [TestCase("preview=%2F%D9%A4%D9%A2%2F1001%2FTravel%20form.pdf", Description = "A page ID in digits of another script")]
    [TestCase("preview=42%2F1001%2FTravel%20form.pdf", Description = "Without the leading slash")]
    [TestCase("preview=%2F42%2F1001%2F", Description = "Without a file name")]
    [TestCase("preview=%2F42%2F1001%2F%20", Description = "With a blank file name")]
    [TestCase("preview=%2F42%2F1001%2F..", Description = "A file name which leads one folder up")]
    [TestCase("preview=%2F42%2F1001%2Fsub%2FTravel%20form.pdf", Description = "More parts than an attachment has")]
    [TestCase("preview=%2F42%2F1001%2FTravel%0Aform.pdf", Description = "A control character in the file name")]
    [TestCase("preview", Description = "Without a value")]
    [TestCase("pageId=42", Description = "Without a preview")]
    public void APreviewOfAnyOtherFormKeepsTheLinkToThePage(string query)
    {
        var page = new Uri($"https://wiki.example.org/confluence/pages/viewpage.action?{query}");
        var html = $"""<li class="search-result"><a class="search-result-link" href="{page.AbsoluteUri}">Travel Policy</a></li>""";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ConfluenceSearchTool.FindAttachmentDownload(WIKI, page), Is.Null);
            Assert.That(ConfluenceSearchTool.FindHitUrls(html, WIKI, WIKI), Is.EqualTo(new[] { page }), "The page is still a result, as before.");
        }
    }

    [Test]
    public void TwoResultsPreviewingTheSameAttachmentAreReadOnce()
    {
        const string HTML = """
            <ol class="search-results">
              <li class="search-result"><a class="search-result-link" href="/confluence/spaces/HR/pages/42/Travel+Policy?preview=%2F42%2F1001%2FTravel%20form.pdf">Travel form.pdf</a></li>
              <li class="search-result"><a class="search-result-link" href="/confluence/display/HR/Travel+Policy?preview=%2F42%2F1001%2FTravel%20form.pdf">Travel form.pdf</a></li>
              <li class="search-result"><a class="search-result-link" href="/confluence/spaces/HR/pages/42/Travel+Policy">Travel Policy</a></li>
            </ol>
            """;

        var hits = ConfluenceSearchTool.FindHitUrls(HTML, WIKI, WIKI);

        Assert.That(hits.Select(hit => hit.AbsoluteUri), Is.EqualTo(new[]
        {
            "https://wiki.example.org/confluence/download/attachments/42/Travel%20form.pdf?api=v2",
            "https://wiki.example.org/confluence/spaces/HR/pages/42/Travel+Policy",
        }), "The page itself is a result of its own.");
    }

    [Test]
    public void APreviewOutsideTheWikiIsNoResult()
    {
        const string HTML = """<li class="search-result"><a class="search-result-link" href="https://elsewhere.example.com/confluence/display/HR/Travel?preview=%2F42%2F1001%2FTravel%20form.pdf">Travel form.pdf</a></li>""";

        Assert.That(ConfluenceSearchTool.FindHitUrls(HTML, WIKI, WIKI), Is.Empty, "Another host would get the sign-in of the user.");
    }

    [TestCase("readTopHits", "maxResults")]
    [TestCase("maxTotalContentCharacters", "maxTotalContentCharacters")]
    [TestCase("allPagesRetrievalTimeoutSeconds", "allPagesRetrievalTimeoutSeconds")]
    public void TheResultsReadAlongDefaultToWhatWebSearchReads(string confluenceSetting, string webSearchSetting)
    {
        IToolImplementation confluence = new ConfluenceSearchTool(null!, null!, null!, null!);
        IToolImplementation webSearch = new WebSearchTool([], null!, null!, NullLogger<WebSearchTool>.Instance);

        var confluenceDefault = confluence.GetSettingsFieldDefaultValue(confluenceSetting, confluence.GetDefinition().SettingsSchema.Properties[confluenceSetting]);
        var webSearchDefault = webSearch.GetSettingsFieldDefaultValue(webSearchSetting, webSearch.GetDefinition().SettingsSchema.Properties[webSearchSetting]);

        Assert.That(confluenceDefault, Is.Not.Null.And.EqualTo(webSearchDefault), "Both searches read their best hits themselves, so they bring about as much content into a chat.");
    }

    private static Uri ParseBaseUrl(string value) => ConfluenceSearchTool.TryParseBaseUrl(value, out var baseUrl)
        ? baseUrl
        : throw new AssertionException($"'{value}' should be a valid base URL.");

    private static string? Cql(Uri searchUrl) => HttpUtility.ParseQueryString(searchUrl.Query)["cql"];
}