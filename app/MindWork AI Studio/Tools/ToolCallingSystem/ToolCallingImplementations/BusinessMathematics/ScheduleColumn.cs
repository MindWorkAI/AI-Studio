using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// A column of a schedule, such as the interest of each payment.
/// </summary>
/// <param name="Key">How the model knows it, e.g., interest.</param>
/// <param name="Column">What the user sees: its name in the language of the app, and how its numbers are shown.</param>
/// <param name="CellOf">Its cell in a row, in the form of TableCells.</param>
/// <typeparam name="T">A row of the schedule.</typeparam>
internal sealed record ScheduleColumn<T>(string Key, TableColumn Column, Func<T, string> CellOf);