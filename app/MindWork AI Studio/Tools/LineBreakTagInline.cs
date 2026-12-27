using Markdig.Syntax.Inlines;

namespace AIStudio.Tools;

/// <summary>
/// Stands for the HTML tag of a line break while Markdig reads a text, see LineBreakTagExtension.
/// </summary>
internal sealed class LineBreakTagInline : LeafInline;