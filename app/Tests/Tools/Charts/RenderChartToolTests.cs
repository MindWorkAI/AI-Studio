using System.Text.Json;
using System.Text.Json.Nodes;

using AIStudio.Chat.Charts;
using AIStudio.Provider.OpenAI;
using AIStudio.Tests.Tools.ToolCalling;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Charts;

namespace AIStudio.Tests.Tools.Charts;

/// <summary>
/// Checks how <c>render_chart</c> reads the chart of a model, refuses a wrong one, and describes its arguments.
/// </summary>
[TestFixture]
public sealed class RenderChartToolTests
{
    private const string BARS = """
        {
          "type": "bar",
          "title": "Sales 2025",
          "unit": "million EUR",
          "x_axis": "category",
          "x_label": "Quarter",
          "x": ["Q1", "Q2", "Q3"],
          "series": [
            { "name": "Product A", "data": [12, 15.5, 9] },
            { "name": "Product B", "data": [7, 8, 11] }
          ],
          "highlight": "Q2"
        }
        """;

    private static readonly RenderChartTool TOOL = new();

    private static JsonElement Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static string Refusal(string json) => Assert.Throws<ArgumentException>(() => RenderChartTool.Execute(Arguments(json)))!.Message;

    [Test]
    public void AWellFormedChartReachesTheAnswer()
    {
        var result = RenderChartTool.Execute(Arguments(BARS));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Chart, Is.Not.Null);
            Assert.That(result.Chart!.Type, Is.EqualTo(ChatChartType.BAR));
            Assert.That(result.Chart.XAxis, Is.EqualTo(ChatChartAxis.CATEGORY));
            Assert.That(result.Chart.X, Is.EqualTo(new[] { "Q1", "Q2", "Q3" }));
            Assert.That(result.Chart.Series[0].Data, Is.EqualTo(new[] { 12, 15.5, 9 }));
            Assert.That(result.Chart.Unit, Is.EqualTo("million EUR"));
            Assert.That(result.Chart.Highlight, Is.EqualTo("Q2"));
        }
    }

    [Test]
    public void TheModelLearnsThatTheChartIsShownButGetsNoDataBack()
    {
        var content = JsonNode.Parse(RenderChartTool.Execute(Arguments(BARS)).ToModelContent())!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(content["shown"]!.GetValue<bool>(), Is.True);
            Assert.That(content["type"]!.GetValue<string>(), Is.EqualTo("bar"));
            Assert.That(content["message"]!.GetValue<string>(), Does.Contain("Do not repeat the data"));
            Assert.That(content["series"], Is.Null);
        }
    }

    [Test]
    public void NullCountsAsLeavingAnOptionalArgumentOut()
    {
        var result = RenderChartTool.Execute(Arguments("""
            {
              "type": "line", "title": "Temperature", "subtitle": null, "unit": null, "x_axis": "category", "x_label": null, "highlight": null,
              "x": ["Mon", "Tue"],
              "series": [{ "name": "Berlin", "data": [3, 5] }]
            }
            """));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Chart!.Subtitle, Is.Null);
            Assert.That(result.Chart.Highlight, Is.Null);
        }
    }

    [Test]
    public void NumbersOnTheXAxisMayArriveAsNumbers()
    {
        var result = RenderChartTool.Execute(Arguments("""
            {
              "type": "scatter", "title": "Height and weight", "x_axis": "number",
              "x": [1.62, "1.75", 1.8],
              "series": [{ "name": "People", "data": [58, 71, 80] }]
            }
            """));

        Assert.That(result.Chart!.X, Is.EqualTo(new[] { "1.62", "1.75", "1.8" }));
    }

    [Test]
    public void TextsOfManyScriptsArriveUnchanged()
    {
        var result = RenderChartTool.Execute(Arguments("""
            {
              "type": "hbar", "title": "ä ß € é ø ş ł ж 日本 한", "x_axis": "category",
              "x": ["日本", "März"],
              "series": [{ "name": "한", "data": [1, 2] }]
            }
            """));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Chart!.Title, Is.EqualTo("ä ß € é ø ş ł ж 日本 한"));
            Assert.That(result.Chart.X, Is.EqualTo(new[] { "日本", "März" }));
            Assert.That(result.Chart.Series[0].Name, Is.EqualTo("한"));
        }
    }

    [TestCase("""{"title": "T", "x": ["a"], "series": [{"name": "s", "data": [1]}]}""", "Missing required argument 'type'", TestName = "A chart without a type")]
    [TestCase("""{"type": "radar", "title": "T", "x": ["a"], "series": [{"name": "s", "data": [1]}]}""", "one of bar, hbar", TestName = "A type the tool does not offer")]
    [TestCase("""{"type": "bar", "x": ["a"], "series": [{"name": "s", "data": [1]}]}""", "Missing required argument 'title'", TestName = "A chart without a title")]
    [TestCase("""{"type": "bar", "title": "T", "x_axis": "category", "series": [{"name": "s", "data": [1]}]}""", "Missing required argument 'x'", TestName = "A chart without an x axis")]
    [TestCase("""{"type": "bar", "title": "T", "x_axis": "category", "x": "a", "series": [{"name": "s", "data": [1]}]}""", "Argument 'x' must be a list", TestName = "An x axis which is no list")]
    [TestCase("""{"type": "bar", "title": "T", "x_axis": "category", "x": [true], "series": [{"name": "s", "data": [1]}]}""", "`x[0]` must be a string", TestName = "An entry which is no string")]
    [TestCase("""{"type": "bar", "title": "T", "x_axis": "category", "x": ["a"]}""", "Missing required argument 'series'", TestName = "A chart without series")]
    [TestCase("""{"type": "bar", "title": "T", "x_axis": "category", "x": ["a"], "series": ["s"]}""", "must be an object with the string 'name'", TestName = "A series which is no object")]
    [TestCase("""{"type": "bar", "title": "T", "x_axis": "category", "x": ["a"], "series": [{"data": [1]}]}""", "`series[0].name` must be a string", TestName = "A series without a name")]
    [TestCase("""{"type": "bar", "title": "T", "x_axis": "category", "x": ["a"], "series": [{"name": "s", "data": ["1"]}]}""", "`series[0].data[0]` must be a number", TestName = "A value written as a string")]
    [TestCase("""{"type": "bar", "title": "T", "x_axis": "category", "x": ["a"], "series": [{"name": "s", "data": [null]}]}""", "`series[0].data[0]` must be a number", TestName = "A gap in a series")]
    [TestCase("""{"type": "bar", "title": "T", "x": ["a"], "series": [{"name": "s", "data": [1]}]}""", "Missing required argument 'x_axis'", TestName = "A chart which does not say what its x axis holds")]
    [TestCase("""{"type": "bar", "title": "T", "x_axis": "date", "x": ["a"], "series": [{"name": "s", "data": [1]}]}""", "one of category, time, number", TestName = "An x axis the tool does not offer")]
    public void AMalformedCallIsRefusedWithWhatWouldBeRight(string json, string expected)
    {
        Assert.That(Refusal(json), Does.Contain(expected));
    }

    [Test]
    public async Task AConfirmationNamesTheChart()
    {
        var description = await TOOL.DescribeCallAsync(Arguments(BARS), DescribedToolCall.Context());

        Assert.That(DescribedToolCall.Show(description), Is.EqualTo("The AI wants to show the chart '[Sales 2025]' in its answer."));
    }

    [TestCase("""{"type": "bar", "x": ["a"], "series": [{"name": "s", "data": [1]}]}""", TestName = "Nobody confirms a malformed chart")]
    [TestCase("""{"type": "bar", "title": "T", "x_axis": "category", "x": ["a", "b"], "series": [{"name": "s", "data": [1]}]}""", TestName = "Nobody confirms a chart which breaks a rule")]
    public async Task ARefusedChartIsRefusedBeforeAnybodyConfirmsIt(string json) =>
        Assert.That(await DescribedToolCall.RefusalBeforehandAndInTheRun<ArgumentException>(TOOL, json, DescribedToolCall.Context()), Is.Not.Empty);

    [Test]
    public void ATextWithHalfACharacterIsRefused()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Refusal("""{"type": "bar", "title": "T", "x_axis": "category", "x": ["\ud83d"], "series": [{"name": "s", "data": [1]}]}"""), Does.Contain("`x[0]` must be a string"));
            Assert.That(Refusal("""{"type": "bar", "title": "T", "x_axis": "category", "x": ["a"], "series": [{"name": "\ud83d", "data": [1]}]}"""), Does.Contain("`series[0].name` must be a string"));
        }
    }

    [Test]
    public void AChartWhichBreaksTheRulesIsRefusedWithAllItsIssues()
    {
        var message = Refusal("""
            {
              "type": "donut", "title": "Shares", "x_axis": "category",
              "x": ["a", "b", "c", "d", "e", "f"],
              "series": [{ "name": "s", "data": [1, 2, -3, 4, 5] }]
            }
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Does.StartWith("The chart was not shown."));
            Assert.That(message, Does.Contain("`series[0].data` has 5 values"));
            Assert.That(message, Does.Contain("at most 5 parts"));
            Assert.That(message, Does.Contain("is negative"));
        }
    }

    [Test]
    public void NothingLeavesAIStudio()
    {
        Assert.That(TOOL.OutboundData, Is.EqualTo(ToolOutboundData.NONE));
    }

    [Test]
    public void OnlyTheChatOffersTheTool()
    {
        var visibility = TOOL.GetDefinition().VisibleIn;
        Assert.That(Enum.GetValues<AIStudio.Tools.Components>().Where(visibility.IsVisibleIn), Is.EqualTo(new[] { AIStudio.Tools.Components.CHAT }), "An assistant hands its answer on as text, and some read it by machine.");
    }

    [Test]
    public void TheSchemaOffersEveryTypeAndAxis()
    {
        var properties = JsonNode.Parse(TOOL.GetDefinition().Function.Parameters.GetRawText())!["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(properties["type"]!["enum"]!.AsArray().Select(value => value!.GetValue<string>()), Is.EqualTo(new[] { "bar", "hbar", "stacked", "line", "area", "donut", "scatter", "heatmap", "kpi" }));
            Assert.That(properties["x_axis"]!["enum"]!.AsArray().Select(value => value!.GetValue<string>()), Is.EqualTo(new[] { "category", "time", "number" }));
        }
    }

    [Test]
    public void TheSchemaStaysValidInStrictMode()
    {
        var schema = JsonNode.Parse(OpenAIStrictToolSchema.FromToolParameters(TOOL.GetDefinition().Function.Parameters).GetRawText())!;
        var series = schema["properties"]!["series"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["required"]!.AsArray().Select(name => name!.GetValue<string>()), Is.EquivalentTo(schema["properties"]!.AsObject().Select(property => property.Key)), "Strict mode wants every argument required.");
            Assert.That(series["items"]!["required"]!.AsArray().Select(name => name!.GetValue<string>()), Is.EquivalentTo(new[] { "name", "data" }), "Strict mode wants every property of a nested object required.");
            Assert.That(series["items"]!["additionalProperties"]!.GetValue<bool>(), Is.False);
            Assert.That(series["type"]!.GetValue<string>(), Is.EqualTo("array"), "A required argument stays as it was.");
        }
    }
}