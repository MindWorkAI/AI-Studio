namespace AIStudio.Tools.Tables;

/// <summary>
/// A column of a table.
/// </summary>
/// <param name="Name">Its name in the header, a single line; empty where the header has a blank corner, as above the names of the rows.</param>
/// <param name="Type">What its cells hold.</param>
internal sealed record TableColumn(string Name, TableColumnType Type);