namespace AIStudio.Tools.FileReading;

/// <summary>
/// How much a workbook holds, see RustService.CountWorkbookContentAsync.
/// </summary>
/// <param name="SheetCount">How many sheets it holds.</param>
/// <param name="FormulaCount">How many cells of all sheets hold a formula, or null when one of the sheets could not be looked through.</param>
public sealed record WorkbookContent(int SheetCount, int? FormulaCount);