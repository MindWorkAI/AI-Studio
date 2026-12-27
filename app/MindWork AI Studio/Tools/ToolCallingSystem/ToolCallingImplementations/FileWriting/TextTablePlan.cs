using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// How a table goes into a CSV or TSV file, as the file stands right now, see TextTables.PlanAsync.
/// </summary>
/// <param name="Target">The file.</param>
/// <param name="Format">How the file writes a table.</param>
/// <param name="Text">What the call writes: the whole table, or only its rows where the file has a header already.</param>
/// <param name="Bytes">How many bytes that takes.</param>
/// <param name="FollowedBytes">How large the file is to which the call adds; 0 when it adds to none.</param>
/// <param name="OtherColumns">The names of the columns of that file, when they are others than those of the table; null when the table fits.</param>
internal sealed record TextTablePlan(FileWriteTarget Target, TableTextFormat Format, TableText Text, long Bytes, long FollowedBytes, IReadOnlyList<string>? OtherColumns);