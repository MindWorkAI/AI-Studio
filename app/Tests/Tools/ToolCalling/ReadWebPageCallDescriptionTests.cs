using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations;

using Microsoft.Extensions.Logging.Abstractions;

using static AIStudio.Tests.Tools.ToolCalling.DescribedToolCall;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks what the confirmation of Read Web Page says the call is about to do.
/// </summary>
/// <remarks>
/// The address itself can carry data out, so the confirmation shows it as the model wrote it, and the server it goes
/// to by a name nobody mistakes for another one.
/// </remarks>
[TestFixture]
public sealed class ReadWebPageCallDescriptionTests
{
    // The model chooses the addresses here, which only the free address choice allows:
    private static readonly Dictionary<string, string> ANY_ADDRESS = new(StringComparer.Ordinal)
    {
        ["freeAddressChoice"] = nameof(FreeAddressChoice.ON),
    };

    private readonly IToolImplementation tool = new ReadWebPageTool(null!, null!, null!, NullLogger<ReadWebPageTool>.Instance);

    [Test]
    public async Task ACallNamesThePageAndItsServer()
    {
        var description = await this.tool.DescribeCallAsync(Arguments("""{"url":"https://www.example.org/reports/2026?lang=de#summary"}"""), Context(ANY_ADDRESS));

        Assert.That(Show(description), Is.EqualTo("The AI wants to read the web page '[https://www.example.org/reports/2026?lang=de#summary]'. To do so, AI Studio contacts the server '[www.example.org]'."));
    }

    [Test]
    public async Task AServerWhoseNameOnlyLooksFamiliarShowsItsAsciiName()
    {
        // The first letter is a Cyrillic а, not a Latin a:
        var description = await this.tool.DescribeCallAsync(Arguments("""{"url":"https://аpple.com/login"}"""), Context(ANY_ADDRESS));

        Assert.That(Show(description), Does.EndWith("To do so, AI Studio contacts the server '[xn--pple-43d.com]'."));
    }

    [Test]
    public async Task NobodyIsAskedAboutAnAddressWhichTheModelMadeUpWhileItMayChooseNone()
    {
        var refusal = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.tool, """{"url":"https://made-up.example/?question=budget"}""", Context());

        Assert.That(refusal, Does.StartWith("Free address choice is off").And.Not.Contain("made-up"));
    }

    [TestCase("""{"url":"file:///Users/example/Documents/AI%20Studio/Sparpläne%20日本.xlsx"}""", TestName = "The address of a file is refused")]
    [TestCase("""{"url":"/Users/example/Documents/AI Studio/Sparpläne 日本.xlsx"}""", TestName = "The path of a file is refused")]
    [TestCase("""{"url":"ftp://example.org/file"}""", TestName = "An address other than HTTP or HTTPS is refused")]
    [TestCase("""{"url":"example.org"}""", TestName = "An address without a scheme is refused")]
    public async Task TheUserReadsWhyAnAddressOtherThanThatOfAWebPageIsRefused(string argumentsJson)
    {
        var refusal = await RefusalBeforehandAndInTheRun<ToolExecutionBlockedException>(this.tool, argumentsJson, Context(ANY_ADDRESS));

        Assert.That(refusal, Is.EqualTo("The AI may load only web pages whose address begins with http:// or https://."), "The text has a translation, and it names no address.");
    }

    [TestCase("{}", TestName = "A call without an address is refused")]
    [TestCase("""{"url":"https://"}""", TestName = "An address without a server is refused")]
    [TestCase("""{"url":"HTTP://[broken"}""", TestName = "A broken address is refused")]
    public void AddressesWhichTheToolRefusesAreRefusedHereAsWell(string argumentsJson) =>
        Assert.That(async () => await this.tool.DescribeCallAsync(Arguments(argumentsJson), Context()), Throws.ArgumentException);
}