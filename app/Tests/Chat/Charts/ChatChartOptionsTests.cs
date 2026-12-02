using System.Text.Json.Nodes;

using AIStudio.Chat.Charts;

namespace AIStudio.Tests.Chat.Charts;

/// <summary>
/// Checks that the ECharts options follow the chart design system.
/// </summary>
[TestFixture]
public sealed class ChatChartOptionsTests
{
    private static ChatChartSpec Spec(ChatChartType type, Action<ChatChartSpec>? change = null)
    {
        var spec = new ChatChartSpec
        {
            Type = type,
            Title = "Sales 2025",
            Unit = "million EUR",
            X = ["Q1", "Q2", "Q3"],
            Series =
            [
                new() { Name = "Product A", Data = [12, 15, 9] },
                new() { Name = "Product B", Data = [7, 8, 11] },
            ],
        };

        change?.Invoke(spec);
        var validation = ChatChartValidator.Check(spec);
        Assert.That(validation.IsValid, Is.True, string.Join('\n', validation.Issues));
        return validation.Spec!;
    }

    private static JsonObject Build(ChatChartSpec spec, bool isDarkMode = false) => ChatChartOptions.Build(spec, ChatChartTheme.For(isDarkMode));

    private static IEnumerable<string> Colors(JsonObject option) => option["color"]!.AsArray().Select(color => color!.GetValue<string>());

    [Test]
    public void TheSeriesTakeTheSlotsOfThePaletteInOrder()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Colors(Build(Spec(ChatChartType.BAR))), Is.EqualTo(ChatChartTheme.LIGHT.Series));
            Assert.That(Colors(Build(Spec(ChatChartType.BAR), isDarkMode: true)), Is.EqualTo(ChatChartTheme.DARK.Series), "The dark palette is its own, not an inversion.");
            Assert.That(Colors(Build(Spec(ChatChartType.BAR))).First(), Is.EqualTo("#046c46"), "Kiefer leads every chart.");
        }
    }

    [Test]
    public void TheOptionHoldsNoFunctions()
    {
        foreach (var type in Enum.GetValues<ChatChartType>().Where(type => type is not ChatChartType.KPI and not ChatChartType.HEATMAP and not ChatChartType.SCATTER and not ChatChartType.DONUT))
            Assert.That(Build(Spec(type)).ToJsonString(), Does.Not.Contain("function"), $"The option of {type} travels to the browser as JSON.");
    }

    [Test]
    public void TwoSeriesGetALegendAndOneDoesNot()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Build(Spec(ChatChartType.BAR))["legend"], Is.Not.Null);
            Assert.That(Build(Spec(ChatChartType.BAR, spec => spec.Series.RemoveAt(1)))["legend"], Is.Null);
        }
    }

    [Test]
    public void BarsAreRoundedOnlyAtTheirDataEnd()
    {
        var series = Build(Spec(ChatChartType.BAR))["series"]!.AsArray();
        var horizontal = Build(Spec(ChatChartType.HBAR))["series"]!.AsArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Radius(series[0]!), Is.EqualTo(new[] { 4, 4, 0, 0 }));
            Assert.That(Radius(horizontal[0]!), Is.EqualTo(new[] { 0, 4, 4, 0 }));
        }
    }

    [Test]
    public void AStackIsRoundedOnlyOnTop()
    {
        var series = Build(Spec(ChatChartType.STACKED))["series"]!.AsArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Radius(series[0]!), Is.EqualTo(new[] { 0, 0, 0, 0 }));
            Assert.That(Radius(series[1]!), Is.EqualTo(new[] { 4, 4, 0, 0 }));
            Assert.That(series.Select(entry => entry!["stack"]!.GetValue<string>()), Is.All.EqualTo("total"));
        }
    }

    [Test]
    public void LinesAreThinAndShowMarkersOnlyOnHover()
    {
        var line = Build(Spec(ChatChartType.LINE))["series"]!.AsArray()[0]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(line["lineStyle"]!["width"]!.GetValue<int>(), Is.EqualTo(2));
            Assert.That(line["showSymbol"]!.GetValue<bool>(), Is.False);
            Assert.That(line["endLabel"]!["show"]!.GetValue<bool>(), Is.True, "Up to four series, a line carries its name at its end.");
        }
    }

    [Test]
    public void TheHighlightIsABandOfSunAndTheOnlyDirectLabel()
    {
        var series = Build(Spec(ChatChartType.BAR, spec => spec.Highlight = "Q2"))["series"]!.AsArray();
        var band = series[0]!["markArea"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(band["itemStyle"]!["color"]!.GetValue<string>(), Is.EqualTo("#f2d264"));
            Assert.That(band["itemStyle"]!["opacity"]!.GetValue<double>(), Is.EqualTo(0.28));
            Assert.That(series[0]!["data"]!.AsArray()[1]!["label"]!["show"]!.GetValue<bool>(), Is.True);
            Assert.That(series[0]!["data"]!.AsArray()[0], Is.InstanceOf<JsonValue>(), "Every other value stays without a label.");
        }
    }

    [Test]
    public void ATimeAxisGetsPairsOfTimestampAndValue()
    {
        var option = Build(Spec(ChatChartType.LINE, spec =>
        {
            spec.XAxis = ChatChartAxis.TIME;
            spec.X = ["2026-01-01T00:00:00Z", "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z"];
        }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(option["xAxis"]!["type"]!.GetValue<string>(), Is.EqualTo("time"));
            Assert.That(option["series"]![0]!["data"]![0]![0]!.GetValue<string>(), Is.EqualTo("2026-01-01T00:00:00Z"));
            Assert.That(option["series"]![0]!["data"]![0]![1]!.GetValue<double>(), Is.EqualTo(12));
        }
    }

    [TestCase(7, 0)]
    [TestCase(15, 8)]
    [TestCase(11, 4)]
    [TestCase(8, 1)]
    public void AHeatmapCellTakesTheStepOfItsValue(double value, int expectedStep)
    {
        Assert.That(ChatChartHeatmap.StepOf(value, 7, 15, 9), Is.EqualTo(expectedStep));
    }

    [Test]
    public void AHeatmapOfEqualValuesTakesTheMiddleStep()
    {
        Assert.That(ChatChartHeatmap.StepOf(5, 5, 5, 9), Is.EqualTo(4));
    }

    [Test]
    public void TheTextOfAHeatmapCellStaysReadable()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ChatChartHeatmap.CellColors(7, 7, 15, ChatChartTheme.LIGHT), Is.EqualTo(("#ecf9ee", "#172a24")), "Dark text on mist.");
            Assert.That(ChatChartHeatmap.CellColors(15, 7, 15, ChatChartTheme.LIGHT), Is.EqualTo(("#0b3c2b", "#fffefa")), "Light text on forest.");
        }
    }

    [Test]
    public void AHeatmapIsNotDrawnWithECharts()
    {
        var heatmap = Spec(ChatChartType.HEATMAP);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ChatChartOptions.UsesECharts(heatmap), Is.False, "The common build of ECharts which comes with the app has no heatmaps.");
            Assert.That(() => Build(heatmap), Throws.ArgumentException);
        }
    }

    [Test]
    public void ADonutSetsOffItsHighlightedPart()
    {
        var option = Build(Spec(ChatChartType.DONUT, spec =>
        {
            spec.Series.RemoveAt(1);
            spec.Highlight = "Q3";
        }));
        var data = option["series"]![0]!["data"]!.AsArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(data.Select(part => part!["selected"]!.GetValue<bool>()), Is.EqualTo(new[] { false, false, true }));
            Assert.That(option["legend"], Is.Null, "A donut labels its parts directly.");
        }
    }

    [Test]
    public void AKpiChartNeedsNoECharts()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ChatChartOptions.UsesECharts(Spec(ChatChartType.KPI, spec => spec.Series.RemoveAt(1))), Is.False);
            Assert.That(ChatChartOptions.UsesECharts(Spec(ChatChartType.BAR)), Is.True);
        }
    }

    private static int[] Radius(JsonNode series) => series["itemStyle"]!["borderRadius"]!.AsArray().Select(value => value!.GetValue<int>()).ToArray();
}