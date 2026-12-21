namespace AIStudio.AIOperations.DocumentStructureAnalysis;

/// <summary>
/// A part of the body of a Word template which takes the content to export: a range of blocks of its outline.
/// </summary>
public sealed record DocumentRegion
{
    /// <summary>
    /// The ID of the region, e.g., "R1", in the order of the body.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the first block of the region in the outline, e.g., "B12".
    /// </summary>
    public string FirstBlock { get; set; } = string.Empty;

    /// <summary>
    /// The ID of the last block of the region in the outline, e.g., "B30".
    /// </summary>
    public string LastBlock { get; set; } = string.Empty;

    /// <summary>
    /// How the region takes the content.
    /// </summary>
    public DocumentRegionKind Kind { get; set; } = DocumentRegionKind.FLOW;

    /// <summary>
    /// What the region holds, in a few words, e.g., "text of the letter".
    /// </summary>
    public string Meaning { get; set; } = string.Empty;

    /// <summary>
    /// What each column holds, from left to right, for a region of aligned columns; empty for any other.
    /// </summary>
    public List<string> Columns { get; set; } = [];

    /// <summary>
    /// How many rows at the top of the table stay as they are, e.g., a row which names the columns, for a region of
    /// aligned columns which is a single table; 0 for any other.
    /// </summary>
    /// <remarks>
    /// The row below them is the pattern of the rows which take the content. They replace it and every row after it
    /// but those at the end which stay, see FooterRows.
    /// </remarks>
    public int HeaderRows { get; set; }

    /// <summary>
    /// How many rows at the end of the table stay as they are, below the rows which take the content, e.g., a row with
    /// a sum, for a region of aligned columns which is a single table; 0 for any other.
    /// </summary>
    public int FooterRows { get; set; }
}