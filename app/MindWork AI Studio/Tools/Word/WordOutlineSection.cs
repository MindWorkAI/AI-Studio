namespace AIStudio.Tools.Word;

/// <summary>
/// A section of a Word template, as a model reads it in the outline of the template.
/// </summary>
public sealed record WordOutlineSection
{
    /// <summary>
    /// The number of the section, starting with 1.
    /// </summary>
    public int Number { get; set; }

    /// <summary>
    /// The ID of the first block of the section; null for a section without blocks.
    /// </summary>
    public string? FirstBlock { get; set; }

    /// <summary>
    /// The ID of the last block of the section; null for a section without blocks.
    /// </summary>
    public string? LastBlock { get; set; }

    /// <summary>
    /// The widths of the columns of the text, in twentieths of a point, from left to right; one entry for a section with one column.
    /// </summary>
    public List<int> ColumnWidths { get; set; } = [];

    /// <summary>
    /// The texts which label the columns, e.g., text boxes above them in the header; null when no column is labeled.
    /// </summary>
    public List<string>? ColumnLabels { get; set; }
}