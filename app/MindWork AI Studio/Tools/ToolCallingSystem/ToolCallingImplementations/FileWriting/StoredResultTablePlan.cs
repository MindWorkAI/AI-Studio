using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.Tables;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// How a stored result goes into a file, as things stand right now, see StoredResultTables.PlanAsync.
/// </summary>
/// <param name="FilePlan">What happens to the file.</param>
/// <param name="Format">The format of the file.</param>
/// <param name="Result">The reference of the result.</param>
/// <param name="Store">The results of the conversation.</param>
internal sealed record StoredResultTablePlan(FileWritePlan FilePlan, TableFileFormat Format, StoredCalculationResult Result, CalculationResultStore Store);