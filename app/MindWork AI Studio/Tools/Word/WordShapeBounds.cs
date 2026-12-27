namespace AIStudio.Tools.Word;

/// <summary>
/// Where a shape lies on its page, in EMU from the top left corner of the page.
/// </summary>
/// <param name="Left">The distance of its left edge from the left edge of the page.</param>
/// <param name="Top">The distance of its top edge from the top edge of the page.</param>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height.</param>
internal readonly record struct WordShapeBounds(long Left, long Top, long Width, long Height);