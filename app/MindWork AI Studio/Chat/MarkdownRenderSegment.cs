namespace AIStudio.Chat;

/// <summary>
/// A part of a message which the chat renders on its own, see MarkdownRenderPlan.
/// </summary>
/// <param name="type">What the part is.</param>
/// <param name="start">Where the part starts in the source of its plan.</param>
/// <param name="length">How long the part is.</param>
/// <param name="fileStart">Where the block of the part starts in the source, its markers included,
/// such as the $$ before a formula or the anchor before the table of a chart. A formula finds its file by
/// it, see PlainFileExport.ExtractFiles.</param>
/// <param name="chartId">The ID of the chart, for a part of the type CHART; otherwise null.</param>
/// <param name="titleStart">Where the title of the chart starts, below its anchor, for a part of the type CHART.</param>
internal sealed class MarkdownRenderSegment(MarkdownRenderSegmentType type, int start, int length, int fileStart, string? chartId = null, int titleStart = -1)
{
    private string? cachedContent;

    public MarkdownRenderSegmentType Type { get; } = type;

    public int Start { get; } = start;

    public int Length { get; } = length;

    public int FileStart { get; } = fileStart;

    public string? ChartId { get; } = chartId;

    public int TitleStart { get; } = titleStart;

    public int RenderKey { get; } = HashCode.Combine(type, start, length, chartId);

    public string GetContent(string source)
    {
        if (this.cachedContent is not null)
            return this.cachedContent;

        this.cachedContent = this.Start == 0 && this.Length == source.Length
            ? source
            : source.Substring(this.Start, this.Length);

        return this.cachedContent;
    }

    /// <summary>
    /// The title and the table of a chart, without its anchor. The chat renders them as Markdown when it cannot show
    /// the chart.
    /// </summary>
    public string GetTitleAndTable(string source) => source[this.TitleStart..(this.Start + this.Length)];
}