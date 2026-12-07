namespace AIStudio.Tools.Word;

/// <summary>
/// Where something lies on a page, in twentieths of a point from the top left corner of the page.
/// </summary>
/// <param name="Left">The distance of the left edge from the left edge of the page.</param>
/// <param name="Top">The distance of the top edge from the top edge of the page.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
internal readonly record struct WordPageBox(int Left, int Top, int Width, int Height)
{
    public int Right => this.Left + this.Width;

    public int Bottom => this.Top + this.Height;
}