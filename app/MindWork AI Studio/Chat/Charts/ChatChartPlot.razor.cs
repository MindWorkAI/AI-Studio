using AIStudio.Components;
using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Chat.Charts;

/// <summary>
/// The plot of a chart, which ECharts draws in the browser, see chat-chart.js.
/// </summary>
/// <remarks>
/// It follows the light or dark theme and the language of the app: a change of either renders it again.
/// </remarks>
public partial class ChatChartPlot : MSGComponentBase
{
    private const string RENDER_FUNCTION = "chatChart.render";
    private const string DISPOSE_FUNCTION = "chatChart.dispose";

    /// <summary>
    /// The chart to draw, of any type which ECharts draws, see ChatChartOptions.UsesECharts.
    /// </summary>
    [Parameter]
    public ChatChart Chart { get; set; } = new();

    [Inject]
    private IJSRuntime JsRuntime { get; init; } = null!;

    private ElementReference plot;
    private string lastRenderSignature = string.Empty;

    private string PlotStyle => $"height: {ChatChartOptions.PlotHeight(this.Chart.Spec)}px;";

    #region Overrides of ComponentBase

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);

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
        if (await this.JsRuntime.TryInvokeVoidAsync(this.CircuitState, RENDER_FUNCTION, this.plot, optionJson, culture.Name))
            this.lastRenderSignature = signature;
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override async ValueTask DisposeResourcesAsync()
    {
        // The ECharts instance has to leave together with its element:
        if (this.lastRenderSignature.Length > 0)
            await this.JsRuntime.TryInvokeVoidAsync(this.CircuitState, DISPOSE_FUNCTION, this.plot);

        await base.DisposeResourcesAsync();
    }

    #endregion
}