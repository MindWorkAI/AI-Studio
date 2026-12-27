namespace AIStudio.Tools.Word;

/// <summary>
/// A column of the text of a section, in twentieths of a point.
/// </summary>
/// <param name="Left">The distance of its left edge from the left edge of the page.</param>
/// <param name="Width">Its width.</param>
/// <param name="SpaceAfter">The space between it and the next column; 0 for the last column.</param>
internal readonly record struct WordColumn(int Left, int Width, int SpaceAfter);