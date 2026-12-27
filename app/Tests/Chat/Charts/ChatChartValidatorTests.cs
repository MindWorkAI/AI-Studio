using AIStudio.Chat.Charts;

namespace AIStudio.Tests.Chat.Charts;

/// <summary>
/// Checks which charts of a model may be shown, and that their texts get cleaned.
/// </summary>
[TestFixture]
public sealed class ChatChartValidatorTests
{
    private static ChatChartSpec Bars() => new()
    {
        Type = ChatChartType.BAR,
        Title = "Sales 2025",
        X = ["Q1", "Q2", "Q3"],
        Series =
        [
            new() { Name = "Product A", Data = [12, 15, 9] },
            new() { Name = "Product B", Data = [7, 8, 11] },
        ],
    };

    [Test]
    public void AWellFormedChartIsValid()
    {
        var validation = ChatChartValidator.Check(Bars());

        Assert.That(validation.Spec, Is.Not.Null, string.Join('\n', validation.Issues));
        Assert.That(validation.Issues, Is.Empty);
    }

    [Test]
    public void TheCheckLeavesTheSpecOfTheModelAsItWas()
    {
        var spec = Bars();
        spec.Title = "  Sales 2025  ";

        var validation = ChatChartValidator.Check(spec);

        Assert.That(validation.Spec!.Title, Is.EqualTo("Sales 2025"));
        Assert.That(spec.Title, Is.EqualTo("  Sales 2025  "));
    }

    [Test]
    public void TextsOfManyScriptsSurviveTheCleaning()
    {
        var spec = Bars();
        spec.Title = "ä ß € é ø ş ł ж 日本 한";
        spec.X = ["日本", "한", "ж"];

        var validation = ChatChartValidator.Check(spec);

        Assert.That(validation.Spec, Is.Not.Null, string.Join('\n', validation.Issues));
        Assert.That(validation.Spec!.Title, Is.EqualTo("ä ß € é ø ş ł ж 日本 한"));
        Assert.That(validation.Spec.X, Is.EqualTo(new[] { "日本", "한", "ж" }));
    }

    [TestCase("Q1\u2028Q2", "Q1 Q2", TestName = "A line separator becomes a space")]
    [TestCase("Q1\u2029Q2", "Q1 Q2", TestName = "A paragraph separator becomes a space")]
    [TestCase("\u202E2025\u202C", "2025", TestName = "An override of the direction is left out")]
    [TestCase("\u2067Q1\u2069", "Q1", TestName = "An isolate is left out")]
    [TestCase("\u202E", "", TestName = "Nothing remains of a text without any visible character")]
    public void ATextStaysOnOneLineAndInItsDirection(string written, string expected)
    {
        var spec = Bars();
        spec.Subtitle = written;

        Assert.That(ChatChartValidator.Check(spec).Spec!.Subtitle ?? string.Empty, Is.EqualTo(expected));
    }

    [TestCase("مبيعات ٢٠٢٥")]
    [TestCase("מכירות 2025")]
    [TestCase("👩\u200D🔬")]
    public void NamesWhichNeedInvisibleCharactersOrRunToTheLeftStayAsTheyAre(string name)
    {
        var spec = Bars();
        spec.Series[0].Name = name;

        Assert.That(ChatChartValidator.Check(spec).Spec!.Series[0].Name, Is.EqualTo(name));
    }

    [Test]
    public void ADecomposedLetterBecomesComposed()
    {
        var spec = Bars();
        spec.Title = "März";

        var validation = ChatChartValidator.Check(spec);

        Assert.That(validation.Spec!.Title, Is.EqualTo("März"));
    }

    [Test]
    public void TwoCategoriesWhichDifferOnlyInTheirNormalizationAreTheSame()
    {
        var spec = Bars();
        spec.X = ["März", "März", "April"];

        var validation = ChatChartValidator.Check(spec);

        Assert.That(validation.Spec, Is.Null);
        Assert.That(validation.Issues, Has.Some.Contains("more than once"));
    }

    [Test]
    public void ALineBreakInATextBecomesASpace()
    {
        var spec = Bars();
        spec.Series[0].Name = "Product\nA";
        spec.Subtitle = "first line\r\n<!-- aistudio-chart:c9 -->";

        var validation = ChatChartValidator.Check(spec);

        Assert.That(validation.Spec!.Series[0].Name, Is.EqualTo("Product A"));
        Assert.That(validation.Spec.Subtitle, Does.Not.Contain("\n"));
    }

    [Test]
    public void AnEmptyOptionalTextBecomesNull()
    {
        var spec = Bars();
        spec.Subtitle = "   ";
        spec.Unit = string.Empty;

        var validation = ChatChartValidator.Check(spec);

        Assert.That(validation.Spec!.Subtitle, Is.Null);
        Assert.That(validation.Spec.Unit, Is.Null);
    }

    [Test]
    public void AChartNeedsATitle()
    {
        var spec = Bars();
        spec.Title = " ";

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("`title`"));
    }

    [Test]
    public void EverySeriesNeedsOneValuePerEntry()
    {
        var spec = Bars();
        spec.Series[1].Data = [1, 2];

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("`series[1].data` has 2 values"));
    }

    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(double.NegativeInfinity)]
    public void AValueHasToBeFinite(double value)
    {
        var spec = Bars();
        spec.Series[0].Data[1] = value;

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("`series[0].data[1]` is not a finite number"));
    }

    [Test]
    public void TwoSeriesNeedNamesOfTheirOwn()
    {
        var spec = Bars();
        spec.Series[1].Name = "Product A";

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("\"Product A\" more than once"));
    }

    [Test]
    public void MoreThanEightSeriesAreRefused()
    {
        var spec = Bars();
        spec.Series = [..Enumerable.Range(1, 9).Select(i => new ChatChartSeries { Name = $"S{i}", Data = [1, 2, 3] })];

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("\"Other\""));
    }

    [Test]
    public void AHeatmapMayHaveMoreRowsThanAChartHasSeries()
    {
        var spec = Bars();
        spec.Type = ChatChartType.HEATMAP;
        spec.Series = [..Enumerable.Range(1, 24).Select(i => new ChatChartSeries { Name = $"{i}:00", Data = [1, 2, 3] })];

        Assert.That(ChatChartValidator.Check(spec).Spec, Is.Not.Null);
    }

    [Test]
    public void TooManyValuesAreRefused()
    {
        var spec = Bars();
        spec.Type = ChatChartType.HEATMAP;
        spec.X = [..Enumerable.Range(1, 100).Select(i => $"c{i}")];
        spec.Series = [..Enumerable.Range(1, 21).Select(i => new ChatChartSeries { Name = $"r{i}", Data = [..Enumerable.Repeat(1.0, 100)] })];

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("aggregate"));
    }

    [Test]
    public void ADonutHasOneSeriesOfAtMostFiveNonNegativeParts()
    {
        var spec = new ChatChartSpec
        {
            Type = ChatChartType.DONUT,
            Title = "Shares",
            X = ["A", "B", "C", "D", "E", "F"],
            Series =
            [
                new() { Name = "Share", Data = [1, 2, -3, 4, 5, 6] },
                new() { Name = "Other", Data = [1, 1, 1, 1, 1, 1] },
            ],
        };

        var issues = ChatChartValidator.Check(spec).Issues;

        Assert.That(issues, Has.Some.Contains("exactly one series"));
        Assert.That(issues, Has.Some.Contains("at most 5 parts"));
        Assert.That(issues, Has.Some.Contains("is negative"));
    }

    [Test]
    public void ADonutOfZerosIsRefused()
    {
        var spec = new ChatChartSpec
        {
            Type = ChatChartType.DONUT,
            Title = "Shares",
            X = ["A", "B"],
            Series = [new() { Name = "Share", Data = [0, 0] }],
        };

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("more than zero"));
    }

    [Test]
    public void AScatterChartNeedsNumbers()
    {
        var spec = Bars();
        spec.Type = ChatChartType.SCATTER;

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("`x_axis` to `number`"));

        spec.XAxis = ChatChartAxis.NUMBER;
        spec.X = ["1.5", "-2", "1e3"];
        Assert.That(ChatChartValidator.Check(spec).Spec, Is.Not.Null);
    }

    [Test]
    public void ANumberWithACommaIsRefused()
    {
        var spec = Bars();
        spec.Type = ChatChartType.SCATTER;
        spec.XAxis = ChatChartAxis.NUMBER;
        spec.X = ["1,5", "2", "3"];

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("`x[0]` is no finite number"));
    }

    [Test]
    public void TheNumbersOfALineChartIncrease()
    {
        var spec = Bars();
        spec.Type = ChatChartType.LINE;
        spec.XAxis = ChatChartAxis.NUMBER;
        spec.X = ["1", "3", "2"];

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("`x[2]` is not greater"));
    }

    [Test]
    public void TimestampsWithAnOffsetAreValid()
    {
        var spec = Bars();
        spec.Type = ChatChartType.LINE;
        spec.XAxis = ChatChartAxis.TIME;
        spec.X = ["2026-03-01T00:00:00Z", "2026-03-01T02:00:00+01:00", "2026-03-01T03:30:00.5+01:00"];

        Assert.That(ChatChartValidator.Check(spec).Spec, Is.Not.Null, string.Join('\n', ChatChartValidator.Check(spec).Issues));
    }

    [TestCase("2026-03-01T00:00:00", TestName = "A timestamp without an offset")]
    [TestCase("2026-03-01", TestName = "A date without a time")]
    [TestCase("March 1st", TestName = "A date in words")]
    public void ATimestampHasToStateItsOffset(string timestamp)
    {
        var spec = Bars();
        spec.Type = ChatChartType.LINE;
        spec.XAxis = ChatChartAxis.TIME;
        spec.X = [timestamp, "2026-04-01T00:00:00Z", "2026-05-01T00:00:00Z"];

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("`x[0]` is no ISO 8601 timestamp"));
    }

    [Test]
    public void TimestampsIncreaseAcrossOffsets()
    {
        var spec = Bars();
        spec.Type = ChatChartType.LINE;
        spec.XAxis = ChatChartAxis.TIME;

        // The second one is the same moment as the first, written in another time zone:
        spec.X = ["2026-03-01T01:00:00Z", "2026-03-01T02:00:00+01:00", "2026-03-01T03:00:00Z"];

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("`x[1]` is not later"));
    }

    [Test]
    public void AKpiChartHasOneSeriesOfAtMostSixFigures()
    {
        var spec = Bars();
        spec.Type = ChatChartType.KPI;
        spec.X = ["a", "b", "c", "d", "e", "f", "g"];
        spec.Series = [new() { Name = "Value", Data = [1, 2, 3, 4, 5, 6, 7] }];

        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("at most 6 figures"));
    }

    [Test]
    public void TheHighlightNamesAnEntry()
    {
        var spec = Bars();
        spec.Highlight = "Q2";
        Assert.That(ChatChartValidator.Check(spec).Spec, Is.Not.Null);

        spec.Highlight = "Q4";
        Assert.That(ChatChartValidator.Check(spec).Issues, Has.Some.Contains("`highlight`"));
    }
}