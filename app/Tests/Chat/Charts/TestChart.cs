using AIStudio.Chat;
using AIStudio.Chat.Charts;

namespace AIStudio.Tests.Chat.Charts;

/// <summary>
/// A small chart for tests, together with the text which stands for it in an answer.
/// </summary>
internal static class TestChart
{
    public const string TITLE = "Sales 2025";

    /// <summary>
    /// The table of the chart, as the text of an answer holds it.
    /// </summary>
    public const string TABLE = "| Quarter | Product A |\n|---|---:|\n| Q1 | 12 |\n| Q2 | 15 |";

    public static ChatChart Create(string id = "c1") => new()
    {
        Id = id,
        Spec = ChatChartValidator.Check(new ChatChartSpec
        {
            Type = ChatChartType.BAR,
            Title = TITLE,
            XLabel = "Quarter",
            X = ["Q1", "Q2"],
            Series = [new() { Name = "Product A", Data = [12, 15] }],
        }).Spec!,
    };

    /// <summary>
    /// The anchor, the title, and the table of the chart.
    /// </summary>
    public static string Markdown(string id = "c1") => ChatChartMarkdown.ToMarkdown(Create(id));

    /// <summary>
    /// An answer which shows the chart between two sentences.
    /// </summary>
    public static ContentText Answer() => new() { Text = $"Here is the chart:\n\n{Markdown()}\n\nQ2 was the strongest.", Charts = [Create()] };

    /// <summary>
    /// The text of the answer as everybody outside the chat reads it.
    /// </summary>
    public const string ANSWER_OUTSIDE_THE_CHAT = $"Here is the chart:\n\n**{TITLE}**\n\n{TABLE}\n\nQ2 was the strongest.";
}