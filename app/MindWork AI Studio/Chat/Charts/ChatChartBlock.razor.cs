using AIStudio.Components;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Chat.Charts;

/// <summary>
/// The card of a chart in an answer: its title, the chart or the table of its data, and a note that the AI
/// created it.
/// </summary>
/// <remarks>
/// The chart is a plot, see ChatChartPlot, or tiles with key figures, see ChatChartFigures. The table is the one
/// in the text of the answer, so it shows what copying and exporting take along.
/// The card follows the light or dark theme of the app, whose change renders the message again.
/// </remarks>
public partial class ChatChartBlock : MSGComponentBase
{
    /// <summary>
    /// The chart to show.
    /// </summary>
    [Parameter]
    public ChatChart Chart { get; set; } = new();

    /// <summary>
    /// The table of the data, as Markdown, as it stands in the text of the answer.
    /// </summary>
    [Parameter]
    public string Table { get; set; } = string.Empty;

    /// <summary>
    /// The file of the table, as PlainFileExport.ExtractFiles read it, or null when it cannot be saved.
    /// </summary>
    [Parameter]
    public MessageFile? TableFile { get; set; }

    /// <summary>
    /// What to show for the file of the table, e.g., a button to save it as CSV.
    /// </summary>
    [Parameter]
    public RenderFragment<MessageFile>? SaveButton { get; set; }

    private bool showTable;

    private string? Subtitle => (this.Chart.Spec.Subtitle, this.Chart.Spec.Unit) switch
    {
        ({ } subtitle, { } unit) when this.Chart.Spec.Type is not ChatChartType.KPI => $"{subtitle} · {unit}",
        ({ } subtitle, _) => subtitle,
        (null, { } unit) when this.Chart.Spec.Type is not ChatChartType.KPI => unit,
        _ => null,
    };

    /// <summary>
    /// The colors of the design system as CSS variables, which the scoped styles of the card and of its parts use.
    /// </summary>
    private string CardStyle
    {
        get
        {
            var theme = ChatChartTheme.For(this.SettingsManager.IsDarkMode);
            return $"--chart-plot: {theme.Plot}; --chart-footer: {theme.PlotFooter}; --chart-tint: {theme.Tint}; --chart-border: {theme.Border}; " +
                   $"--chart-ink: {theme.Ink}; --chart-text: {theme.Text}; --chart-secondary: {theme.TextSecondary}; --chart-muted: {theme.Muted}; " +
                   $"--chart-sun: {theme.Sun}; --chart-accent: {theme.Series[0]}; --chart-font: {ChatChartTheme.FONT_FAMILY};";
        }
    }

    private void ShowTable(bool show) => this.showTable = show;
}