using System.Text.Json.Nodes;

using AIStudio.Assistants.BeyondFactsLab;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.Web;

namespace AIStudio.Tests.BeyondFactsLab;

/// <summary>
/// Checks when the BeyondFacts Lab tells the text the search for literature found as literature: only when a tool
/// returned its address and the agent read the page.
/// </summary>
[TestFixture]
public sealed class BflStoryVerificationTests
{
    private const string URL = "https://example.org/nachtschichten";

    private const string PAGE = """
        # Nachtschichten

        Seit dem Frühjahr pflegt sie ihre Mutter. Die Nacht
        gehört mir nicht mehr, sagt sie, und lacht dabei.
        """;

    private static readonly BflLiteratureAnswer ANSWER = new("Anna Beispiel", "Nachtschichten", URL, "Eine Tochter pflegt ihre Mutter und arbeitet nachts.", "Die Nacht gehört mir nicht mehr");

    [Test]
    public void ATextFromAPageWhichAToolReturnedAndTheAgentReadIsLiterature()
    {
        var verified = BflStoryVerification.Verify(ANSWER, FromTools(URL), [Read(URL, PAGE)]);

        Assert.That(verified, Is.EqualTo(ANSWER));
    }

    [Test]
    public void AnAddressNoToolReturnedIsMadeUp()
    {
        var verified = BflStoryVerification.Verify(ANSWER, FromTools("https://example.org/anderer-text"), [Read(URL, PAGE)]);

        Assert.That(verified, Is.Null);
    }

    [Test]
    public void APageTheAgentDidNotReadIsNoSource()
    {
        var search = new ToolInvocationTrace { ToolId = ToolSelectionRules.WEB_SEARCH_TOOL_ID, WasExecuted = true, Status = ToolInvocationTraceStatus.SUCCESS, Arguments = { ["query"] = "Nachtschichten" } };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflStoryVerification.Verify(ANSWER, FromTools(URL), [search]), Is.Null);
            Assert.That(BflStoryVerification.Verify(ANSWER, FromTools(URL), [Read("https://example.org/anderer-text", PAGE)]), Is.Null);
        }
    }

    [Test]
    public void APageWhichDidNotOpenIsNoSource()
    {
        var failed = Read(URL, PAGE);
        failed.Status = ToolInvocationTraceStatus.ERROR;
        var blocked = Read(URL, PAGE);
        blocked.Status = ToolInvocationTraceStatus.BLOCKED;
        blocked.WasExecuted = false;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflStoryVerification.Verify(ANSWER, FromTools(URL), [failed]), Is.Null);
            Assert.That(BflStoryVerification.Verify(ANSWER, FromTools(URL), [blocked]), Is.Null);
            Assert.That(BflStoryVerification.Verify(ANSWER, FromTools(URL), [Read(URL, string.Empty)]), Is.Null);
            Assert.That(BflStoryVerification.Verify(ANSWER, FromTools(URL), [new ToolInvocationTrace { ToolId = ToolSelectionRules.READ_WEB_PAGE_TOOL_ID, WasExecuted = true, Status = ToolInvocationTraceStatus.SUCCESS, Arguments = { ["url"] = URL } }]), Is.Null);
        }
    }

    [Test]
    public void TheSamePageCountsWithoutItsFragment()
    {
        var verified = BflStoryVerification.Verify(ANSWER with { Url = $"{URL}#absatz-2" }, FromTools(URL), [Read(URL, PAGE)]);

        Assert.That(verified, Is.Not.Null);
    }

    [Test]
    public void AQuotationWhichIsNotOnThePageIsLeftOut()
    {
        var verified = BflStoryVerification.Verify(ANSWER with { Quote = "Ich habe keine Nacht mehr für mich." }, FromTools(URL), [Read(URL, PAGE)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(verified, Is.Not.Null);
            Assert.That(verified!.Quote, Is.Empty);
            Assert.That(verified.Story, Is.EqualTo(ANSWER.Story));
        }
    }

    [Test]
    public void AQuotationCountsApartFromSpacesAndTheNormalizationOfItsLetters()
    {
        var decomposed = "Die Nacht geho\u0308rt mir nicht mehr";
        var verified = BflStoryVerification.Verify(ANSWER with { Quote = decomposed }, FromTools(URL), [Read(URL, PAGE)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(verified?.Quote, Is.EqualTo(decomposed));
            Assert.That(BflStoryVerification.IsOnPage("Die  Nacht\ngehört", PAGE), Is.True);
            Assert.That(BflStoryVerification.IsOnPage(string.Empty, PAGE), Is.False);
        }
    }

    [Test]
    public void ALongQuotationIsLeftOut()
    {
        var page = new string('a', BflStory.MAX_QUOTE_CHARACTERS + 10);
        var verified = BflStoryVerification.Verify(ANSWER with { Quote = page }, FromTools(URL), [Read(URL, page)]);

        Assert.That(verified?.Quote, Is.Empty);
    }

    [Test]
    public void AnAuthorOrAWorkOutOfBoundsIsNoSource()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflStoryVerification.Verify(ANSWER with { Author = new string('a', BflStory.MAX_SOURCE_CHARACTERS + 1) }, FromTools(URL), [Read(URL, PAGE)]), Is.Null);
            Assert.That(BflStoryVerification.Verify(ANSWER with { Work = string.Empty }, FromTools(URL), [Read(URL, PAGE)]), Is.Null);
        }
    }

    [Test]
    public void TheTextOfAPageComesFromTheResultOfReadWebPage()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BflStoryVerification.PageTextOf(Read(URL, PAGE)), Is.EqualTo(PAGE));
            Assert.That(BflStoryVerification.PageTextOf(new ToolInvocationTrace { JsonResult = new JsonArray() }), Is.Empty);
            Assert.That(BflStoryVerification.PageTextOf(new ToolInvocationTrace { JsonResult = new JsonObject { ["content"] = new JsonObject { ["text_content"] = 42 } } }), Is.Empty);
        }
    }

    /// <summary>
    /// Builds the addresses the tools of a request returned, as ChatThread.RuntimeWebAddressesFromTools holds them.
    /// </summary>
    /// <param name="urls">The addresses.</param>
    private static HashSet<string> FromTools(params string[] urls)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var url in urls)
        {
            Assert.That(WebAddresses.TryCreateRequestKey(url, out var key), Is.True);
            keys.Add(key!);
        }

        return keys;
    }

    /// <summary>
    /// Builds a call of Read Web Page which ran, with its result as ReadWebPageTool returns it.
    /// </summary>
    /// <param name="url">The address the agent read.</param>
    /// <param name="text">The text of the page.</param>
    private static ToolInvocationTrace Read(string url, string text) => new()
    {
        ToolId = ToolSelectionRules.READ_WEB_PAGE_TOOL_ID,
        WasExecuted = true,
        Status = ToolInvocationTraceStatus.SUCCESS,
        Arguments = { ["url"] = url },
        JsonResult = new JsonObject
        {
            ["url"] = url,
            ["status"] = text.Length is 0 ? "empty response" : "complete",
            ["content"] = new JsonObject { ["text_content"] = text }
        }
    };
}