namespace AIStudio.Chat;

/// <summary>
/// What a part of a message is, see MarkdownRenderPlan.
/// </summary>
internal enum MarkdownRenderSegmentType
{
    /// <summary>
    /// Markdown, which the chat renders with ExportableMarkdown.
    /// </summary>
    MARKDOWN,

    /// <summary>
    /// A formula of its own, which the chat renders with MathJaxBlock.
    /// </summary>
    MATH_BLOCK,

    /// <summary>
    /// A chart which a tool placed into the answer, which the chat renders with ChatChartBlock. The part is
    /// the table of its data; its block starts at the anchor, see ChatChartMarkdown.
    /// </summary>
    CHART,
}