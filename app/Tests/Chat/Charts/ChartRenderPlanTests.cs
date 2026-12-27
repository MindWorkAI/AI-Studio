using AIStudio.Chat;
using AIStudio.Chat.Charts;
using AIStudio.Tools;

namespace AIStudio.Tests.Chat.Charts;

/// <summary>
/// Checks how the chat finds the charts in the text of an answer, and that their tables stay files to save.
/// </summary>
[TestFixture]
public sealed class ChartRenderPlanTests
{
    private static string ChartMarkdown(string id = "c1") => ChatChartMarkdown.ToMarkdown(new ChatChart
    {
        Id = id,
        Spec = ChatChartValidator.Check(new ChatChartSpec
        {
            Type = ChatChartType.BAR,
            Title = "Sales 2025",
            XLabel = "Quarter",
            X = ["Q1", "Q2"],
            Series = [new() { Name = "Product A", Data = [12, 15] }],
        }).Spec!,
    });

    private const string TABLE = "| Quarter | Product A |\n|---|---:|\n| Q1 | 12 |\n| Q2 | 15 |";

    [Test]
    public void AChartBetweenTwoTextsBecomesAPartOfItsOwn()
    {
        var plan = MarkdownRenderPlanner.Build($"Here is the chart:\n\n{ChartMarkdown()}\n\nQ2 was the strongest.");
        var parts = plan.Segments.Select(segment => $"{segment.Type}: {segment.GetContent(plan.Source)}");

        Assert.That(parts, Is.EqualTo(new[] { "MARKDOWN: Here is the chart:\n\n", $"CHART: {TABLE}", "MARKDOWN: \nQ2 was the strongest." }));
    }

    [Test]
    public void TheChartPartKnowsItsChartAndItsWholeBlock()
    {
        var plan = MarkdownRenderPlanner.Build($"Intro\n\n{ChartMarkdown("c7")}");
        var chart = plan.Segments.Single(segment => segment.Type is MarkdownRenderSegmentType.CHART);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(chart.ChartId, Is.EqualTo("c7"));
            Assert.That(chart.GetBlock(plan.Source), Is.EqualTo(ChartMarkdown("c7")), "Without its chart, the answer shows the whole block as Markdown.");
        }
    }

    [Test]
    public void AnAnswerWhichStartsWithAChartIsNoHtml()
    {
        var plan = MarkdownRenderPlanner.Build($"{ChartMarkdown()}\n\nDone.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plan.Source, Does.Not.StartWith("```"), "The anchor is an HTML comment, but the answer is no HTML to show as code.");
            Assert.That(plan.Segments[0].Type, Is.EqualTo(MarkdownRenderSegmentType.CHART));
        }
    }

    [Test]
    public void AnAnchorInACodeBlockIsCode()
    {
        var text = $"```\n{ChartMarkdown()}\n```";

        Assert.That(MarkdownRenderPlanner.Build(text).Segments.Select(segment => segment.Type), Is.EqualTo(new[] { MarkdownRenderSegmentType.MARKDOWN }));
    }

    [Test]
    public void AnAnchorWithoutATableStaysMarkdown()
    {
        var text = "<!-- aistudio-chart:c1 -->\n**Sales**\n\nNo table here.\n\nNor here.\n\nAnd not here.";

        Assert.That(MarkdownRenderPlanner.Build(text).Segments.Select(segment => segment.Type), Is.EqualTo(new[] { MarkdownRenderSegmentType.MARKDOWN }));
    }

    [Test]
    public void TheTableOfAChartStaysAFileToSave()
    {
        var plan = MarkdownRenderPlanner.Build($"Here is the chart:\n\n{ChartMarkdown()}\n\nQ2 was the strongest.");
        var chart = plan.Segments.Single(segment => segment.Type is MarkdownRenderSegmentType.CHART);
        var files = PlainFileExport.ExtractFiles(plan, ';');

        Assert.That(files.Select(file => file.Position), Does.Contain(chart.Start), "The card of the chart finds the CSV file of its table by where the table starts.");
    }

    [Test]
    public void AnExportWithAFormulaKeepsTheTitleAndTheTableOfAChart()
    {
        var text = $"$$\na = b\n$$\n\n{ChartMarkdown()}\n\nQ2 was the strongest.";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(MarkdownFormulaBlocks.ForPandoc(text), Does.EndWith($"**Sales 2025**\n\n{TABLE}\n\nQ2 was the strongest."));
            Assert.That(MarkdownFormulaBlocks.ForMarkdig(text), Does.EndWith($"**Sales 2025**\n\n{TABLE}\n\nQ2 was the strongest."));
        }
    }

    [Test]
    public void TheRawTextWhileStreamingLeavesOutTheAnchors()
    {
        var text = $"Here is the chart:\n\n{ChartMarkdown()}\n\nDone.";

        var shown = ChatChartMarkdown.WithoutAnchors(text);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shown, Does.Not.Contain("aistudio-chart"));
            Assert.That(shown, Does.Contain("| Q1 | 12 |"));
            Assert.That(ChatChartMarkdown.WithoutAnchors("No chart."), Is.EqualTo("No chart."));
        }
    }
}