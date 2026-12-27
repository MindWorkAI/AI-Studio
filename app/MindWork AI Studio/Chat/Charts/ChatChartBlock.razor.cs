using AIStudio.Components;
using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Chat.Charts;

/// <summary>
/// The card of a chart in an answer: its title, the chart or the table of its data, and a note that the AI
/// created it.
/// </summary>
/// <remarks>
/// The chart is drawn with ECharts in the browser, see chat-chart.js; a KPI chart shows its figures as tiles
/// instead. The table is the one in the text of the answer, so it shows what copying and exporting take along.
/// The card follows the light or dark theme of the app, whose change renders the message again.
/// </remarks>
public partial class ChatChartBlock : MSGComponentBase
{
    private const string RENDER_FUNCTION = "chatChart.render";
    private const string DISPOSE_FUNCTION = "chatChart.dispose";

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

    [Inject]
    private IJSRuntime JsRuntime { get; init; } = null!;

    private ElementReference plot;
    private bool showTable;
    private bool hasPlot;
    private string lastRenderSignature = string.Empty;

    private ChatChartTheme Theme => ChatChartTheme.For(this.SettingsManager.IsDarkMode);

    private string? Subtitle => (this.Chart.Spec.Subtitle, this.Chart.Spec.Unit) switch
    {
        ({ } subtitle, { } unit) when this.Chart.Spec.Type is not ChatChartType.KPI => $"{subtitle} · {unit}",
        ({ } subtitle, _) => subtitle,
        (null, { } unit) when this.Chart.Spec.Type is not ChatChartType.KPI => unit,
        _ => null,
    };

    /// <summary>
    /// The colors of the design system as CSS variables, which the scoped styles of the card use.
    /// </summary>
    private string CardStyle
    {
        get
        {
            var theme = this.Theme;
            return $"--chart-plot: {theme.Plot}; --chart-footer: {theme.PlotFooter}; --chart-tint: {theme.Tint}; --chart-border: {theme.Border}; " +
                   $"--chart-ink: {theme.Ink}; --chart-text: {theme.Text}; --chart-secondary: {theme.TextSecondary}; --chart-muted: {theme.Muted}; " +
                   $"--chart-sun: {theme.Sun}; --chart-accent: {theme.Series[0]}; --chart-font: {ChatChartTheme.FONT_FAMILY};";
        }
    }

    #region Overrides of ComponentBase

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        if (this.showTable || !ChatChartOptions.UsesECharts(this.Chart.Spec))
            return;

        var isDarkMode = this.SettingsManager.IsDarkMode;
        var culture = I18N.I.Culture;
        var signature = $"{this.Chart.Id}|{isDarkMode}|{culture.Name}";
        if (string.Equals(signature, this.lastRenderSignature, StringComparison.Ordinal))
            return;

        //
        // Remember what the browser shows only when it really got the call: a call which was lost while the
        // connection was down has to be made again after the reconnect.
        //
        var optionJson = ChatChartOptions.Build(this.Chart.Spec, ChatChartTheme.For(isDarkMode), culture).ToJsonString();
        if (!await this.JsRuntime.TryInvokeVoidAsync(this.CircuitState, RENDER_FUNCTION, this.plot, optionJson, culture.Name))
            return;

        this.lastRenderSignature = signature;
        this.hasPlot = true;
    }

    #endregion

    private async Task ShowTableAsync(bool show)
    {
        if (show == this.showTable)
            return;

        // The element of the chart leaves with the switch, and its ECharts instance has to leave with it:
        if (show)
            await this.DisposePlotAsync();

        this.showTable = show;
    }

    private async Task DisposePlotAsync()
    {
        if (!this.hasPlot)
            return;

        this.hasPlot = false;
        this.lastRenderSignature = string.Empty;
        await this.JsRuntime.TryInvokeVoidAsync(this.CircuitState, DISPOSE_FUNCTION, this.plot);
    }

    #region Overrides of MSGComponentBase

    protected override async ValueTask DisposeResourcesAsync()
    {
        await this.DisposePlotAsync();
        await base.DisposeResourcesAsync();
    }

    #endregion
}