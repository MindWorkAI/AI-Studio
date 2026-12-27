using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Chat.Charts;

/// <summary>
/// The key figures of a KPI chart, each as a tile with its value, its unit, and its name.
/// </summary>
/// <remarks>
/// The colors arrive as CSS variables from the card, see ChatChartBlock.
/// </remarks>
public partial class ChatChartFigures : ComponentBase
{
    /// <summary>
    /// The spec of a KPI chart, which has exactly one series.
    /// </summary>
    [Parameter]
    public ChatChartSpec Spec { get; set; } = new();

    private string FigureClass(int index) => string.Equals(this.Spec.X[index], this.Spec.Highlight, StringComparison.Ordinal)
        ? "chat-chart-figure chat-chart-figure-highlight"
        : "chat-chart-figure";

    private string FigureValue(int index) => ChatChartNumberFormat.Display(this.Spec.Series[0].Data[index], I18N.I.Culture);
}