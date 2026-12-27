using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Chat.Charts;

namespace AIStudio.Tests.Chat.Charts;

/// <summary>
/// Checks that the ECharts options follow the chart design system.
/// </summary>
[TestFixture]
public sealed class ChatChartOptionsTests
{
    private static readonly CultureInfo ENGLISH = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo GERMAN = CultureInfo.GetCultureInfo("de-DE");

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

    private static JsonObject Build(ChatChartSpec spec, bool isDarkMode = false, CultureInfo? culture = null) => ChatChartOptions.Build(spec, ChatChartTheme.For(isDarkMode), culture ?? ENGLISH);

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
        foreach (var type in Enum.GetValues<ChatChartType>().Where(type => type is not ChatChartType.KPI and not ChatChartType.SCATTER and not ChatChartType.DONUT))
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
            Assert.That(option["series"]![0]!["data"]![0]![0]!.GetValue<string>(), Is.EqualTo("2026-01-01T00:00:00.000Z"));
            Assert.That(option["series"]![0]!["data"]![0]![1]!.GetValue<double>(), Is.EqualTo(12));
        }
    }

    [Test]
    public void ATimeAxisShowsTheTimesAsTheModelWroteThem()
    {
        var option = Build(Spec(ChatChartType.LINE, spec =>
        {
            spec.XAxis = ChatChartAxis.TIME;
            spec.X = ["2026-06-01T00:00:00+02:00", "2026-07-01T00:00:00+02:00", "2026-11-01T00:00:00+01:00"];
        }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(option["useUTC"]!.GetValue<bool>(), Is.True, "ECharts would convert the times to the time zone of the computer.");
            Assert.That(
                option["series"]![0]!["data"]!.AsArray().Select(point => point![0]!.GetValue<string>()),
                Is.EqualTo(new[] { "2026-06-01T00:00:00.000Z", "2026-07-01T00:00:00.000Z", "2026-11-01T00:00:00.000Z" }));
        }
    }

    [TestCase(ChatChartType.BAR)]
    [TestCase(ChatChartType.STACKED)]
    public void TheTooltipOfABarNamesItsTime(ChatChartType type)
    {
        var times = Build(Spec(type, spec =>
        {
            spec.XAxis = ChatChartAxis.TIME;
            spec.X = ["2026-01-01T00:00:00Z", "2026-02-01T00:00:00Z", "2026-03-01T00:00:00Z"];
        }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(times["tooltip"]!["trigger"]!.GetValue<string>(), Is.EqualTo("axis"), "Only the tooltip of the axis has the time as its heading.");
            Assert.That(Build(Spec(type))["tooltip"]!["trigger"]!.GetValue<string>(), Is.EqualTo("item"));
        }
    }

    [Test]
    public void TheTooltipOfAPointNamesItsPlace()
    {
        var series = Build(Spec(ChatChartType.SCATTER, spec =>
        {
            spec.XAxis = ChatChartAxis.NUMBER;
            spec.X = ["45", "60.5", "82"];
            spec.XLabel = "Area in m²";
        }))["series"]![0]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(series["dimensions"]!.ToJsonString(), Is.EqualTo(new JsonArray("Area in m²", "million EUR").ToJsonString()));
            Assert.That(series["encode"]!["tooltip"]!.ToJsonString(), Is.EqualTo("[0,1]"));
        }
    }

    [Test]
    public void TheNumbersFollowTheLanguageOfTheApp()
    {
        var bar = Spec(ChatChartType.BAR, spec =>
        {
            spec.Highlight = "Q2";
            spec.Series[0].Data = [12, 15000.5, 9];
        });
        var donut = Spec(ChatChartType.DONUT, spec => spec.Series = [new() { Name = "Product A", Data = [1, 1, 2] }]);
        var heatmap = Spec(ChatChartType.HEATMAP, spec => spec.Series[0].Data = [0.5, 15000.5, 9]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Build(bar, culture: ENGLISH)["series"]![0]!["data"]![1]!["label"]!["formatter"]!.GetValue<string>(), Is.EqualTo("15,000.5"));
            Assert.That(Build(bar, culture: GERMAN)["series"]![0]!["data"]![1]!["label"]!["formatter"]!.GetValue<string>(), Is.EqualTo("15.000,5"));
            Assert.That(Build(donut, culture: GERMAN)["series"]![0]!["data"]![0]!["label"]!["formatter"]!.GetValue<string>(), Does.StartWith("{b}\n25,0"));
            Assert.That(Build(heatmap, culture: GERMAN)["series"]![0]!["data"]![0]!["label"]!["formatter"]!.GetValue<string>(), Is.EqualTo("0,5"));
            Assert.That(Build(heatmap, culture: GERMAN)["visualMap"]!["text"]!.ToJsonString(), Is.EqualTo("[\"15.000,5\",\"0,5\"]"));
        }
    }

    [Test]
    public void AHeatmapNamesItsTimesInTheLanguageOfTheApp()
    {
        var heatmap = Spec(ChatChartType.HEATMAP, spec =>
        {
            spec.XAxis = ChatChartAxis.TIME;
            spec.X = ["2026-01-31T00:00:00Z", "2026-02-28T00:00:00Z", "2026-03-31T00:00:00Z"];
            spec.Highlight = "2026-02-28T00:00:00Z";
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Build(heatmap, culture: GERMAN)["xAxis"]!["data"]![0]!.GetValue<string>(), Is.EqualTo("31.01.2026"));
            Assert.That(Build(heatmap, culture: GERMAN)["xAxis"]!["data"]![1]!["value"]!.GetValue<string>(), Is.EqualTo("28.02.2026"));
            Assert.That(Build(heatmap, culture: ENGLISH)["xAxis"]!["data"]![0]!.GetValue<string>(), Is.EqualTo("1/31/2026"));
        }
    }

    [Test]
    public void AHeatmapHasOneSeriesPerRow()
    {
        var option = Build(Spec(ChatChartType.HEATMAP));
        var series = option["series"]!.AsArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(series.Select(row => row!["type"]!.GetValue<string>()), Is.All.EqualTo("heatmap"));
            Assert.That(series.Select(row => row!["name"]!.GetValue<string>()), Is.EqualTo(new[] { "Product A", "Product B" }), "The tooltip of a cell names its row.");
            Assert.That(series[1]!["data"]![2]!["value"]!.ToJsonString(), Is.EqualTo("[2,1,11]"), "A cell is its column, its row, and its value.");
            Assert.That(option["yAxis"]!["inverse"]!.GetValue<bool>(), Is.True, "The first row stands on top, as in the table.");
            Assert.That(option["legend"], Is.Null, "The rows stand at the y axis.");
        }
    }

    [Test]
    public void AHeatmapIsColoredFromItsSmallestToItsLargestValue()
    {
        var scale = Build(Spec(ChatChartType.HEATMAP))["visualMap"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scale["min"]!.GetValue<double>(), Is.EqualTo(7));
            Assert.That(scale["max"]!.GetValue<double>(), Is.EqualTo(15));
            Assert.That(scale["inRange"]!["color"]!.AsArray().Select(color => color!.GetValue<string>()), Is.EqualTo(ChatChartTheme.LIGHT.Sequential));
        }
    }

    [Test]
    public void TheTextOfAHeatmapCellStaysReadable()
    {
        var series = Build(Spec(ChatChartType.HEATMAP, spec =>
        {
            spec.X = ["Q1", "Q2", "Q3", "Q4"];
            spec.Series = [new() { Name = "Product A", Data = [0, 4.9, 5, 8] }];
        }))["series"]!;

        Assert.That(
            series[0]!["data"]!.AsArray().Select(cell => cell!["label"]!["color"]!.GetValue<string>()),
            Is.EqualTo(new[] { "#172a24", "#172a24", "#fffefa", "#fffefa" }),
            "Dark text on mist, light text on forest.");
    }

    [Test]
    public void AHeatmapOfEqualValuesKeepsReadableText()
    {
        var series = Build(Spec(ChatChartType.HEATMAP, spec => spec.Series = [new() { Name = "Product A", Data = [5, 5, 5] }]))["series"]!;
        Assert.That(series[0]!["data"]![0]!["label"]!["color"]!.GetValue<string>(), Is.EqualTo("#172a24"), "The scale shows its middle, which is light.");
    }

    [Test]
    public void AHeatmapOfEqualValuesShowsNoScale()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ShowsScale([5, 5, 5]), Is.False);
            Assert.That(ShowsScale([5, 5, 6]), Is.True);
        }

        static bool ShowsScale(List<double> values) => Build(Spec(ChatChartType.HEATMAP, spec => spec.Series = [new() { Name = "Product A", Data = values }]))["visualMap"]!["show"]!.GetValue<bool>();
    }

    [TestCase(7, 12, true)]
    [TestCase(24, 12, false)]
    [TestCase(7, 1234567.25, false)]
    public void AHeatmapShowsItsValuesOnlyWhenTheyFitIntoTheirCells(int columns, double value, bool showsValues)
    {
        var option = Build(Spec(ChatChartType.HEATMAP, spec =>
        {
            spec.X = [.. Enumerable.Range(1, columns).Select(column => $"Day {column}")];
            spec.Series = [new() { Name = "Product A", Data = [.. Enumerable.Repeat(value, columns)] }];
        }));

        Assert.That(option["series"]![0]!["label"]!["show"]!.GetValue<bool>(), Is.EqualTo(showsValues));
    }

    [TestCase(ChatChartType.HBAR)]
    [TestCase(ChatChartType.HEATMAP)]
    public void ALongNameOfARowLeavesSpaceForThePlot(ChatChartType type)
    {
        Assert.That(Build(Spec(type))["yAxis"]!["axisLabel"]!["overflow"]!.GetValue<string>(), Is.EqualTo("truncate"));
    }

    [Test]
    public void AHeatmapFramesItsHighlightedColumn()
    {
        var option = Build(Spec(ChatChartType.HEATMAP, spec => spec.Highlight = "Q2"));
        var rows = option["series"]!.AsArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows.Select(row => row!["data"]![1]!["itemStyle"]!["borderColor"]!.GetValue<string>()), Is.All.EqualTo("#f2d264"));
            Assert.That(rows.Select(row => row!["data"]![0]!["itemStyle"]), Is.All.Null, "Every other column stays without a frame.");
            Assert.That(option["xAxis"]!["data"]![1]!["value"]!.GetValue<string>(), Is.EqualTo("Q2"), "The name of the column stands out, too.");
        }
    }

    [Test]
    public void AHeatmapGrowsWithItsRows()
    {
        var two = Spec(ChatChartType.HEATMAP);
        var three = Spec(ChatChartType.HEATMAP, spec => spec.Series.Add(new() { Name = "Product C", Data = [1, 2, 3] }));
        Assert.That(ChatChartOptions.PlotHeight(three), Is.GreaterThan(ChatChartOptions.PlotHeight(two)));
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
        var figures = Spec(ChatChartType.KPI, spec => spec.Series.RemoveAt(1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ChatChartOptions.UsesECharts(figures), Is.False);
            Assert.That(() => Build(figures), Throws.ArgumentException);
            Assert.That(ChatChartOptions.UsesECharts(Spec(ChatChartType.BAR)), Is.True);
        }
    }

    private static int[] Radius(JsonNode series) => series["itemStyle"]!["borderRadius"]!.AsArray().Select(value => value!.GetValue<int>()).ToArray();
}