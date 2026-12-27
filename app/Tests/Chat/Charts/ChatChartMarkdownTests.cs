using AIStudio.Chat;
using AIStudio.Chat.Charts;

namespace AIStudio.Tests.Chat.Charts;

/// <summary>
/// Checks the text which stands for a chart in an answer: its anchor and its table.
/// </summary>
[TestFixture]
public sealed class ChatChartMarkdownTests
{
    private static ChatChart Chart(Action<ChatChartSpec>? change = null)
    {
        var spec = new ChatChartSpec
        {
            Type = ChatChartType.BAR,
            Title = "Sales 2025",
            Subtitle = "per quarter",
            Unit = "million EUR",
            XLabel = "Quarter",
            X = ["Q1", "Q2"],
            Series =
            [
                new() { Name = "Product A", Data = [12, 15.25] },
                new() { Name = "Product B", Data = [-7, 0.5] },
            ],
        };

        change?.Invoke(spec);
        return new() { Id = "c1", ToolCallId = "call_1", Spec = ChatChartValidator.Check(spec).Spec! };
    }

    [Test]
    public void TheTextHoldsTheAnchorTheTitleAndTheTable()
    {
        const string EXPECTED = """
            <!-- aistudio-chart:c1 -->
            **Sales 2025** · per quarter

            | Quarter | Product A (million EUR) | Product B (million EUR) |
            |---|---:|---:|
            | Q1 | 12 | -7 |
            | Q2 | 15.25 | 0.5 |
            """;

        Assert.That(ChatChartMarkdown.ToMarkdown(Chart()), Is.EqualTo(EXPECTED.ReplaceLineEndings("\n")));
    }

    [Test]
    public void TheTextEndsItsLinesWithLineFeeds()
    {
        var markdown = ChatChartMarkdown.ToMarkdown(Chart());

        Assert.That(markdown, Does.Not.Contain("\r"));
        Assert.That(markdown, Does.Not.EndWith("\n"));
    }

    [Test]
    public void TheAnchorIsReadAgain()
    {
        var firstLine = ChatChartMarkdown.ToMarkdown(Chart()).Split('\n')[0];

        Assert.That(ChatChartMarkdown.TryReadAnchor(firstLine, out var id), Is.True);
        Assert.That(id, Is.EqualTo("c1"));
    }

    [TestCase("  <!-- aistudio-chart:c-12 -->  ", "c-12")]
    [TestCase("<!-- aistudio-chart:c1 -->", "c1")]
    public void AnAnchorIsFound(string line, string expectedId)
    {
        Assert.That(ChatChartMarkdown.TryReadAnchor(line, out var id), Is.True);
        Assert.That(id, Is.EqualTo(expectedId));
    }

    [TestCase("<!-- aistudio-chart: -->", TestName = "An anchor without an ID")]
    [TestCase("<!-- aistudio-chart:C1 -->", TestName = "An ID with an uppercase letter")]
    [TestCase("<!-- aistudio-chart:c1 --> text", TestName = "Text after the anchor")]
    [TestCase("<!-- aistudio-chart:c1-->", TestName = "An anchor without the space")]
    [TestCase("<!-- aistudio-chart:c1 --><!-- x -->", TestName = "Another comment after the anchor")]
    [TestCase("<!-- other comment -->", TestName = "Another comment")]
    public void AnythingElseIsNoAnchor(string line)
    {
        Assert.That(ChatChartMarkdown.TryReadAnchor(line, out _), Is.False);
    }

    [TestCase("")]
    [TestCase("C1")]
    [TestCase("c1 -->")]
    [TestCase("c_1")]
    public void AnInvalidIdGetsNoAnchor(string id)
    {
        Assert.That(() => ChatChartMarkdown.Anchor(id), Throws.ArgumentException);
    }

    [Test]
    public void TextsOfManyScriptsAppearUnchanged()
    {
        var chart = Chart(spec =>
        {
            spec.Title = "ä ß € é ø ş ł ж 日本 한";
            spec.Subtitle = null;
            spec.X = ["日本", "März"];
        });

        var markdown = ChatChartMarkdown.ToMarkdown(chart);

        Assert.That(markdown, Does.Contain("**ä ß € é ø ş ł ж 日本 한**\n"));
        Assert.That(markdown, Does.Contain("| 日本 |"));
        Assert.That(markdown, Does.Contain("| März |"), "The decomposed letter arrives composed.");
    }

    [TestCase("2026-01-01T00:00:00Z", "2026-02-01T00:00:00Z", "2026-01-01", TestName = "Dates stand without their time")]
    [TestCase("2026-03-01T00:00:00+01:00", "2026-04-01T00:00:00+02:00", "2026-03-01", TestName = "Dates stand without their time, also across daylight saving time")]
    [TestCase("2026-01-01T00:00:00+01:00", "2026-01-01T12:00:00+01:00", "2026-01-01T00:00:00+01:00", TestName = "Times stay as the model wrote them")]
    public void TheTableHoldsTheTimestamps(string first, string second, string expected)
    {
        var markdown = ChatChartMarkdown.ToMarkdown(Chart(spec =>
        {
            spec.XAxis = ChatChartAxis.TIME;
            spec.X = [first, second];
        }));

        Assert.That(markdown, Does.Contain($"| {expected} | 12 |"));
    }

    [Test]
    public void APipeInALabelKeepsTheTableIntact()
    {
        var chart = Chart(spec =>
        {
            spec.X = ["A | B", "C"];
            spec.Series[0].Name = "x|y";
        });

        var markdown = ChatChartMarkdown.ToMarkdown(chart);

        Assert.That(markdown, Does.Contain(@"| A \| B |"));
        Assert.That(markdown, Does.Contain(@" x\|y (million EUR) |"));
    }

    [Test]
    public void MarkdownInATitleIsEscaped()
    {
        var chart = Chart(spec => spec.Title = "**bold** <b>html</b> [link](x) $x$");

        var markdown = ChatChartMarkdown.ToMarkdown(chart);

        Assert.That(markdown, Does.Contain(@"**\*\*bold\*\* \<b\>html\</b\> \[link\](x) \$x\$**"));
    }

    [TestCase(0, "0")]
    [TestCase(1234567.5, "1234567.5")]
    [TestCase(-0.125, "-0.125")]
    [TestCase(1.602176634e-19, "1.602176634E-19")]
    [TestCase(6.02214076e23, "6.02214076E+23")]
    [TestCase(0.000001234567890123, "0.000001234567890123")]
    [TestCase(0.00001, "0.00001")]
    [TestCase(-0.0000125, "-0.0000125")]
    [TestCase(0.1 + 0.2, "0.30000000000000004")]
    [TestCase(123456789012345.6, "123456789012345.6")]
    public void AValueIsWrittenTheSameInEveryLanguage(double value, string expected)
    {
        var culture = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new("de-DE");
            Assert.That(ChatChartMarkdown.FormatValue(value), Is.EqualTo(expected));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }
    }

    [TestCase(0.000001234567890123)]
    [TestCase(0.1 + 0.2)]
    [TestCase(1.602176634e-19)]
    [TestCase(-987654.321)]
    [TestCase(double.Epsilon)]
    [TestCase(double.MaxValue)]
    public void AValueReadsBackAsTheSameNumber(double value)
    {
        var written = ChatChartMarkdown.FormatValue(value);

        Assert.That(double.Parse(written, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(value), $"The table is the canonical data of the chart, but {written} reads back as another number.");
    }

    [Test]
    public void ACloneOfAnAnswerHasChartsOfItsOwn()
    {
        var original = new ContentText { Text = "answer", Charts = [Chart()] };

        var clone = (ContentText)original.DeepClone();
        clone.Charts[0].Spec.Series[0].Data[0] = 99;
        clone.Charts[0].Spec.X[0] = "changed";

        Assert.That(clone.Charts, Has.Count.EqualTo(1));
        Assert.That(original.Charts[0].Spec.Series[0].Data[0], Is.EqualTo(12));
        Assert.That(original.Charts[0].Spec.X[0], Is.EqualTo("Q1"));
    }
}