using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.ToolCallingSystem;

namespace AIStudio.Tests.Tools.ToolCalling;

/// <summary>
/// Checks the readers every tool shares, where the web search tests do not already.
/// </summary>
/// <remarks>
/// The web search tests cover strings, positive integers, and a single choice through the
/// arguments of that tool. What is left are a required string which arrives empty and a list of
/// choices, which the web search does not have: a data source a model names has to be one the
/// tool offered, and the refusal has to say which ones those are. The mail tools add booleans,
/// dates, and single lines which go into a search, and the search in a file a list of such lines.
/// </remarks>
[TestFixture]
public sealed class ToolArgumentReaderTests
{
    private static readonly string[] OFFERED = ["alpha", "beta", "gamma"];

    private const string WHEN_LEFT_OUT = "to search all of them";

    [TestCase("""{"query":""}""")]
    [TestCase("""{"query":"   "}""")]
    public void AnEmptyRequiredStringIsRefusedAsEmpty(string json)
    {
        var message = Refusal(() => ToolArgumentReader.ReadRequiredString(Arguments(json), "query"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.Contain("'query'").And.Contain("a non-empty string"), "The argument arrived, so calling it missing would make the model look for a typo in the name.");
            Assert.That(message, Does.Not.Contain("Leave it out"));
        }
    }

    [TestCase("""{}""", "Missing required argument 'query'.")]
    [TestCase("""{"query":" "}""", "Argument 'query' must be a non-empty string, but was \" \".")]
    [TestCase("""{"query":"much too long"}""", "Argument 'query' must be at most 10 characters long, but had 13.")]
    [TestCase("""{"query":"a\nb"}""", "Argument 'query' must not contain control characters such as line breaks. Write it as a single line.")]
    public void ARequiredLineIsRefusedWithoutAWayAroundIt(string json, string expectedMessage)
    {
        Assert.That(Refusal(() => ToolArgumentReader.ReadRequiredLine(Arguments(json), "query", 10)), Is.EqualTo(expectedMessage));
    }

    [TestCase("""{}""", "Missing required argument 'image'.")]
    [TestCase("""{"image":null}""", "Missing required argument 'image'.")]
    [TestCase("""{"image":0}""", "Argument 'image' must be a positive integer, but was 0.")]
    [TestCase("""{"image":1.5}""", "Argument 'image' must be a positive integer, but was 1.5.")]
    [TestCase("""{"image":"2"}""", "Argument 'image' must be a positive integer, but was \"2\".")]
    public void ARequiredNumberIsRefusedWithoutAWayAroundIt(string json, string expectedMessage)
    {
        Assert.That(Refusal(() => ToolArgumentReader.ReadRequiredPositiveInt(Arguments(json), "image")), Is.EqualTo(expectedMessage));
    }

    [TestCase("""{}""", null)]
    [TestCase("""{"exponent":null}""", null)]
    [TestCase("""{"exponent":-1000}""", -1_000)]
    [TestCase("""{"exponent":0}""", 0)]
    [TestCase("""{"exponent":1000}""", 1_000)]
    public void ANumberWithinItsRangeComesThrough(string json, int? expected) => Assert.That(ToolArgumentReader.ReadOptionalInt(Arguments(json), "exponent", -1_000, 1_000, WHEN_LEFT_OUT), Is.EqualTo(expected));

    [TestCase("1001")]
    [TestCase("-1001")]
    [TestCase("1.5")]
    [TestCase("\"2\"")]
    [TestCase("99999999999")]
    public void ANumberOutsideOfItsRangeIsRefused(string value) =>
        Assert.That(Refusal(() => ToolArgumentReader.ReadOptionalInt(Arguments($$"""{"exponent":{{value}}}"""), "exponent", -1_000, 1_000, WHEN_LEFT_OUT)), Is.EqualTo($"Argument 'exponent' must be a whole number from -1,000 to 1,000, but was {value}. Leave it out to search all of them."));

    [TestCase("1")]
    [TestCase("366")]
    public void ARequiredNumberWithinItsRangeComesThrough(string value) =>
        Assert.That(ToolArgumentReader.ReadRequiredInt(Arguments($$"""{"periods":{{value}}}"""), "periods", 1, 366).ToString(CultureInfo.InvariantCulture), Is.EqualTo(value));

    [TestCase("{}", "Missing required argument 'periods'.")]
    [TestCase("""{"periods":0}""", "Argument 'periods' must be a whole number from 1 to 366, but was 0.")]
    [TestCase("""{"periods":"12"}""", "Argument 'periods' must be a whole number from 1 to 366, but was \"12\".")]
    public void ARequiredNumberOutsideOfItsRangeIsRefused(string json, string expectedMessage) =>
        Assert.That(Refusal(() => ToolArgumentReader.ReadRequiredInt(Arguments(json), "periods", 1, 366)), Is.EqualTo(expectedMessage));

    [Test]
    public void ARequiredLineAndNumberComeThrough()
    {
        var arguments = Arguments("""{"query":" 日本 ß ","image":2}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolArgumentReader.ReadRequiredLine(arguments, "query", 10), Is.EqualTo("日本 ß"));
            Assert.That(ToolArgumentReader.ReadRequiredPositiveInt(arguments, "image"), Is.EqualTo(2));
        }
    }

    [TestCase("""{}""")]
    [TestCase("""{"ids":null}""")]
    public void AListLeftOutIsNotSet(string json)
    {
        Assert.That(ToolArgumentReader.ReadOptionalChoices(Arguments(json), "ids", OFFERED, WHEN_LEFT_OUT), Is.Null);
    }

    [Test]
    public void OfferedValuesComeThroughOnceEachInTheirOrder()
    {
        var choices = ToolArgumentReader.ReadOptionalChoices(Arguments("""{"ids":["gamma"," alpha ","gamma"]}"""), "ids", OFFERED, WHEN_LEFT_OUT);
        Assert.That(choices, Is.EqualTo(new[] { "gamma", "alpha" }));
    }

    [TestCase("[]")]
    [TestCase("\"alpha\"")]
    [TestCase("5")]
    public void AnEmptyListOrNoListIsRefusedWithTheValuesThatWouldDo(string value)
    {
        var message = Refusal(() => ToolArgumentReader.ReadOptionalChoices(Arguments($$"""{"ids":{{value}}}"""), "ids", OFFERED, WHEN_LEFT_OUT));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.Contain("'ids'").And.Contain("a list of one or more of alpha, beta, gamma"));
            Assert.That(message, Does.Contain($"but was {value}."));
            Assert.That(message, Does.Contain($"Leave it out {WHEN_LEFT_OUT}."), "An empty list asks for nothing; what leaving it out does is the way the model wanted.");
        }
    }

    [TestCase("\"delta\"")]
    [TestCase("\"Alpha\"")]
    [TestCase("5")]
    [TestCase("null")]
    public void AValueNotOfferedIsRefusedOnItsOwn(string value)
    {
        var message = Refusal(() => ToolArgumentReader.ReadOptionalChoices(Arguments($$"""{"ids":["alpha",{{value}}]}"""), "ids", OFFERED, WHEN_LEFT_OUT));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.Contain("'ids'").And.Contain("one of alpha, beta, gamma"));
            Assert.That(message, Does.Contain($"but one was {value}."), "The model has to find out which of its values the tool means.");
            Assert.That(message, Does.Not.Contain("\"alpha\""), "Only the wrong value comes back, not the whole list the model sent.");
            Assert.That(message, Does.Contain("Leave it out"));
        }
    }

    [Test]
    public void AGuidIsRepeatedBackWhole()
    {
        var id = Guid.NewGuid().ToString();
        var message = Refusal(() => ToolArgumentReader.ReadOptionalChoices(Arguments($$"""{"ids":["{{id}}"]}"""), "ids", OFFERED, WHEN_LEFT_OUT));

        Assert.That(message, Does.Contain($"but one was \"{id}\"."), "Data sources are named by their GUIDs; a shortened one would leave the model guessing.");
    }

    [TestCase("true", true)]
    [TestCase("false", false)]
    public void ABooleanComesThroughAsItIs(string value, bool expected)
    {
        Assert.That(ToolArgumentReader.ReadOptionalBoolean(Arguments($$"""{"is_unread":{{value}}}"""), "is_unread", WHEN_LEFT_OUT), Is.EqualTo(expected));
    }

    [TestCase("\"true\"")]
    [TestCase("1")]
    [TestCase("\"yes\"")]
    public void AnythingButABooleanIsRefused(string value)
    {
        var message = Refusal(() => ToolArgumentReader.ReadOptionalBoolean(Arguments($$"""{"is_unread":{{value}}}"""), "is_unread", WHEN_LEFT_OUT));

        Assert.That(message, Does.Contain("'is_unread' must be true or false").And.Contain($"Leave it out {WHEN_LEFT_OUT}."));
    }

    [Test]
    public void ARequiredBooleanCannotBeLeftOut()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolArgumentReader.ReadRequiredBoolean(Arguments("""{"is_unread":true}"""), "is_unread"), Is.True);
            Assert.That(ToolArgumentReader.ReadRequiredBoolean(Arguments("""{"is_unread":false}"""), "is_unread"), Is.False);
            Assert.That(Refusal(() => ToolArgumentReader.ReadRequiredBoolean(Arguments("{}"), "is_unread")), Is.EqualTo("Missing required argument 'is_unread'."));
            Assert.That(Refusal(() => ToolArgumentReader.ReadRequiredBoolean(Arguments("""{"is_unread":"true"}"""), "is_unread")), Does.Contain("'is_unread' must be true or false").And.Not.Contain("Leave it out"));
        }
    }

    [TestCase("2026-09-01", "2026-09-01T00:00:00+02:00")]
    [TestCase("2026-09-01T14:30", "2026-09-01T14:30:00+02:00")]
    [TestCase("2026-09-01T14:30:15", "2026-09-01T14:30:15+02:00")]
    [TestCase("2026-09-01T14:30:00+05:00", "2026-09-01T14:30:00+05:00")]
    [TestCase("2026-09-01T14:30:00Z", "2026-09-01T14:30:00+00:00")]
    public void ADateWithoutAnOffsetIsReadInTheTimeZoneOfTheUser(string value, string expected)
    {
        var pointInTime = ToolArgumentReader.ReadOptionalDateTime(Arguments($$"""{"after":"{{value}}"}"""), "after", UserTimeZone(), WHEN_LEFT_OUT);
        var expectedPointInTime = DateTimeOffset.Parse(expected, CultureInfo.InvariantCulture);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pointInTime, Is.EqualTo(expectedPointInTime));
            Assert.That(pointInTime?.Offset, Is.EqualTo(expectedPointInTime.Offset), "The same instant with another offset would hide which zone was assumed.");
        }
    }

    [TestCase("\"yesterday\"")]
    [TestCase("\"01.09.2026\"")]
    [TestCase("\"2026-9-1\"")]
    [TestCase("\"2026-02-30\"")]
    [TestCase("20260901")]
    public void ADateInAnotherFormIsRefused(string value)
    {
        var message = Refusal(() => ToolArgumentReader.ReadOptionalDateTime(Arguments($$"""{"after":{{value}}}"""), "after", UserTimeZone(), WHEN_LEFT_OUT));

        Assert.That(message, Does.Contain("'after' must be a date such as 2026-09-01").And.Contain($"Leave it out {WHEN_LEFT_OUT}."));
    }

    [Test]
    public void ALineComesThroughTrimmed()
    {
        Assert.That(ToolArgumentReader.ReadOptionalLine(Arguments("""{"from":"  alice@example.org "}"""), "from", 20, WHEN_LEFT_OUT), Is.EqualTo("alice@example.org"));
    }

    [TestCase("\"\"", "must not be empty")]
    [TestCase("\"   \"", "must not be empty")]
    [TestCase("\"alice@example.org and bob@example.org\"", "must be at most 20 characters long, but had 37")]
    [TestCase("\"alice\\nbob\"", "must not contain control characters")]
    public void AnEmptyOrLongOrBrokenLineIsRefused(string value, string expectedReason)
    {
        var message = Refusal(() => ToolArgumentReader.ReadOptionalLine(Arguments($$"""{"from":{{value}}}"""), "from", 20, WHEN_LEFT_OUT));

        Assert.That(message, Does.Contain($"'from' {expectedReason}").And.Contain($"Leave it out {WHEN_LEFT_OUT}."), "In a search, an empty line would match everything. Whatever was wrong, leaving the argument out is always a way out.");
    }

    [Test]
    public void LinesComeThroughTrimmedOnceEachInTheirOrder()
    {
        var lines = ToolArgumentReader.ReadRequiredLines(Arguments("""{"phrases":[" Kündigung ","日本","Kündigung","Ж ж"]}"""), "phrases", 5, 20);

        Assert.That(lines, Is.EqualTo(new[] { "Kündigung", "日本", "Ж ж" }));
    }

    [TestCase("""{}""", "Missing required argument 'phrases'")]
    [TestCase("""{"phrases":null}""", "Missing required argument 'phrases'")]
    [TestCase("""{"phrases":[]}""", "'phrases' must be a list of 1 to 3 strings")]
    [TestCase("""{"phrases":"Kündigung"}""", "'phrases' must be a list of 1 to 3 strings")]
    [TestCase("""{"phrases":["a","b","c","d"]}""", "'phrases' must hold at most 3 values, but held 4")]
    [TestCase("""{"phrases":["a","  "]}""", "Every value of argument 'phrases' must be a non-empty string, but one was \"  \"")]
    [TestCase("""{"phrases":["a",5]}""", "Every value of argument 'phrases' must be a non-empty string, but one was 5")]
    [TestCase("""{"phrases":["a much longer phrase than allowed"]}""", "Every value of argument 'phrases' must be at most 20 characters long, but one had 33")]
    [TestCase("""{"phrases":["a\nb"]}""", "Every value of argument 'phrases' must be a single line")]
    public void AMissingOrBrokenListOfLinesIsRefused(string json, string expectedReason)
    {
        var message = Refusal(() => ToolArgumentReader.ReadRequiredLines(Arguments(json), "phrases", 3, 20));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.Contain(expectedReason));
            Assert.That(message, Does.Not.Contain("Leave it out"), "The argument is required, so leaving it out is no way out.");
        }
    }

    [Test]
    public void ATextComesThroughExactlyAsItIs()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolArgumentReader.ReadRequiredText(Arguments("""{"content":"  Größe 日本 \ud83d\ude00\r\n\n"}"""), "content"), Is.EqualTo("  Größe 日本 😀\r\n\n"), "A file may begin with an indentation and ends with a line break.");
            Assert.That(ToolArgumentReader.ReadRequiredText(Arguments("""{"content":""}"""), "content"), Is.Empty);
        }
    }

    [TestCase("""{}""", "Missing required argument 'content'")]
    [TestCase("""{"content":null}""", "Missing required argument 'content'")]
    [TestCase("""{"content":["a"]}""", "'content' must be a string")]
    [TestCase("""{"content":"a\u0000b"}""", "holds the character NUL")]
    [TestCase("""{"content":"Half of an emoji: \ud83d"}""", "'content'")]
    public void AMissingOrBrokenTextIsRefused(string json, string expectedReason) => Assert.That(Refusal(() => ToolArgumentReader.ReadRequiredText(Arguments(json), "content")), Does.Contain(expectedReason));

    [Test]
    public void NamesComeTrimmedAndTheirValuesExactlyAsTheyAre()
    {
        var pairs = ToolArgumentReader.ReadOptionalNamedValues(Arguments("""{"placeholders":[{"name":" meeting.date ","value":" Größe 日本\n"},{"name":"title","value":""}]}"""), "placeholders", "to pass none");
        var groups = ToolArgumentReader.ReadOptionalNamedValueGroups(Arguments("""{"rows":[{"values":[{"name":"a","value":"1"},{"name":"b","value":"2"}]},{"values":[{"name":"a","value":"3"}]}]}"""), "rows", "to pass none");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pairs, Is.EqualTo(new NamedArgumentValue[] { new("meeting.date", " Größe 日本\n"), new("title", string.Empty) }));
            Assert.That(groups.Select(group => string.Join(',', group.Select(pair => pair.Name + pair.Value))), Is.EqualTo(new[] { "a1,b2", "a3" }));
        }
    }

    [TestCase("{}")]
    [TestCase("""{"list":null}""")]
    [TestCase("""{"list":[]}""")]
    public void AListOfObjectsMayBeLeftOut(string json)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ToolArgumentReader.ReadOptionalNamedValues(Arguments(json), "list", "to pass none"), Is.Empty);
            Assert.That(ToolArgumentReader.ReadOptionalNamedValueGroups(Arguments(json), "list", "to pass none"), Is.Empty);
        }
    }

    [TestCase("""{"list":{"title":"x"}}""")]
    [TestCase("""{"list":["x"]}""")]
    [TestCase("""{"list":[{"name":"title"}]}""")]
    [TestCase("""{"list":[{"name":"title","value":null}]}""")]
    [TestCase("""{"list":[{"name":"title","value":5}]}""")]
    [TestCase("""{"list":[{"name":" ","value":"x"}]}""")]
    [TestCase("""{"list":[{"value":"x"}]}""")]
    [TestCase("""{"list":[{"name":"title","value":"a\u0000b"}]}""")]
    public void ABrokenNameWithItsValueIsRefused(string json)
    {
        var inGroup = json.Replace("""{"list":[""", """{"list":[{"values":[""").Replace("]}", "]}]}");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Refusal(() => ToolArgumentReader.ReadOptionalNamedValues(Arguments(json), "list", "to pass none")), Does.Contain("'list'").And.Contain("Leave it out to pass none"));
            Assert.That(Refusal(() => ToolArgumentReader.ReadOptionalNamedValueGroups(Arguments(inGroup), "list", "to pass none")), Does.Contain("'list'").And.Contain("Leave it out to pass none"));
        }
    }

    [TestCase("""{"list":[{"values":[]}]}""")]
    [TestCase("""{"list":[{"name":"title","value":"x"}]}""")]
    public void AGroupWithoutAnyValueIsRefused(string json) => Assert.That(Refusal(() => ToolArgumentReader.ReadOptionalNamedValueGroups(Arguments(json), "list", "to pass none")), Does.Contain("which holds at least one object"));

    private static JsonElement Arguments(string json) => JsonSerializer.Deserialize<JsonElement>(json);

    /// <summary>
    /// A time zone two hours ahead of UTC, all year round, so that no test depends on the computer or on daylight saving time.
    /// </summary>
    private static TimeZoneInfo UserTimeZone() => TimeZoneInfo.CreateCustomTimeZone("AI Studio test zone", TimeSpan.FromHours(2), "AI Studio test zone", "AI Studio test zone");

    /// <summary>
    /// Runs a reader which has to refuse its argument and returns what it said.
    /// </summary>
    private static string Refusal(Action read) => Assert.Throws<ArgumentException>(read)!.Message;
}