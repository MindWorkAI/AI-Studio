using System.Text.Json.Serialization;

namespace AIStudio.Tools.Word;

/// <summary>
/// The rows and columns of a table of the body of a Word template, as a model reads them in the outline of the template.
/// </summary>
/// <remarks>
/// They tell a model how a table takes the content: cell by cell as places next to their labels, e.g., a table of the
/// properties of a document, or row by row, e.g., a table of entries with notes beside them, whose rows only show
/// samples. The outline lists only the first rows of a table, since they tell that as well as all of them, and the last
/// rows of a longer one, which may stay below the entries, e.g., a sum.
/// </remarks>
public sealed record WordOutlineTable
{
    /// <summary>
    /// The widths of the columns of the table, from its grid, in twentieths of a point, from left to right.
    /// </summary>
    public List<int> ColumnWidths { get; set; } = [];

    /// <summary>
    /// The texts which label the columns from outside the table, e.g., text boxes above them in the header; null when
    /// no column has one.
    /// </summary>
    public List<string>? ColumnLabels { get; set; }

    /// <summary>
    /// The first rows of the table, each as the texts of its cells, from left to right; an empty text for an empty cell.
    /// </summary>
    public List<List<string>> Rows { get; set; } = [];

    /// <summary>
    /// The last rows of the table which Rows does not list, as the texts of their cells, e.g., a row with a sum below
    /// the samples of entries; null when Rows lists every row.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<List<string>>? LastRows { get; set; }

    /// <summary>
    /// How many rows the table has.
    /// </summary>
    public int RowCount { get; set; }

    /// <summary>
    /// How many rows at the top of the table Word repeats as its header on every page.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int HeaderRows { get; set; }

    /// <summary>
    /// For each row of the table, whether it has one cell for each column of the grid, none of them merged with another.
    /// </summary>
    /// <remarks>
    /// A model never reads this: AI Studio checks with it whether a row can be the pattern of the rows which take the content.
    /// </remarks>
    [JsonIgnore]
    public List<bool> UniformRows { get; set; } = [];
}