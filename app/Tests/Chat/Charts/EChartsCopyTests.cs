using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using AIStudio.Assistants.VisualBriefing;
using AIStudio.Chat.Charts;
using AIStudio.Tools;

namespace AIStudio.Tests.Chat.Charts;

/// <summary>
/// Checks that the copy of Apache ECharts which comes with the app knows every kind of chart which AI Studio offers.
/// </summary>
/// <remarks>
/// ECharts leaves the plot empty when it does not know a kind of chart, without any error. The smaller builds of
/// ECharts lack some: the common build, which the app shipped first, knows neither radar charts nor heatmaps.
/// The tests run no JavaScript, so they look for the place where the script gives a series or component its name.
/// </remarks>
[TestFixture]
public sealed partial class EChartsCopyTests
{
    private static readonly WebRootFiles WEB_ROOT_FILES = new();

    private HashSet<string> knownNames = [];

    [OneTimeSetUp]
    public async Task ReadTheNamesInTheScript()
    {
        var script = await WEB_ROOT_FILES.ReadTextAsync(VisualBriefingArtifactService.ECHARTS_PATH);
        Assert.That(script, Is.Not.Empty, "The app comes without ECharts.");
        this.knownNames = [.. AssignedName().Matches(script).Select(match => match.Groups["name"].Value)];
    }

    private static IEnumerable<ChatChartType> ChatCharts() => Enum.GetValues<ChatChartType>().Where(type => type is not ChatChartType.KPI);

    private static IEnumerable<VisualBriefingChartKind> BriefingCharts() => Enum.GetValues<VisualBriefingChartKind>();

    [TestCaseSource(nameof(ChatCharts))]
    public void TheCopyKnowsEveryChartOfTheChat(ChatChartType type)
    {
        var isScatter = type is ChatChartType.SCATTER;
        var validation = ChatChartValidator.Check(new ChatChartSpec
        {
            Type = type,
            Title = "Sales",
            XAxis = isScatter ? ChatChartAxis.NUMBER : ChatChartAxis.CATEGORY,
            X = isScatter ? ["1", "2", "3"] : ["Q1", "Q2", "Q3"],
            Series = [new() { Name = "Product A", Data = [12, 15, 9] }],
        });

        var option = ChatChartOptions.Build(validation.Spec!, ChatChartTheme.LIGHT, CultureInfo.InvariantCulture);
        Assert.That(SeriesTypes(option), Is.Not.Empty.And.SubsetOf(this.knownNames));
    }

    [TestCaseSource(nameof(BriefingCharts))]
    public void TheCopyKnowsEveryChartOfAVisualBriefing(VisualBriefingChartKind kind)
    {
        var option = VisualBriefingChartCompiler.Compile(new()
        {
            Kind = kind,
            Categories = ["Q1", "Q2", "Q3"],
            Series = [new() { Name = "Sales", Values = [12, 15, 9] }],
        });

        Assert.That(SeriesTypes(JsonNode.Parse(option.GetRawText())!), Is.Not.Empty.And.SubsetOf(this.knownNames));
    }

    [Test]
    public void TheCopyKnowsTheColorScaleOfAHeatmap()
    {
        Assert.That(this.knownNames, Does.Contain("visualMap.continuous"));
    }

    private static IEnumerable<string> SeriesTypes(JsonNode option) => option["series"]!.AsArray().Select(series => series!["type"]!.GetValue<string>()).Distinct();

    /// <summary>
    /// A name which the script assigns, such as <c>e.type="heatmap"</c>. A comparison, such as <c>"heatmap"===e</c>, is none.
    /// </summary>
    [GeneratedRegex(@"(?<!=)=""(?<name>[A-Za-z.]+)""")]
    private static partial Regex AssignedName();
}