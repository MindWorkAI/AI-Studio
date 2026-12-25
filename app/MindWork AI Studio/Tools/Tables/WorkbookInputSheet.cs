using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.Tables;

/// <summary>
/// The texts on the sheet of an Excel file which holds the input values of a table, in the language of AI Studio.
/// </summary>
/// <param name="Name">The name of the sheet.</param>
/// <param name="NameHeader">What stands above the names of the values.</param>
/// <param name="ValueHeader">What stands above the values.</param>
internal sealed record WorkbookInputSheet(string Name, string NameHeader, string ValueHeader)
{
    private const string DEFAULT_NAME = "Inputs";

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(WorkbookInputSheet).Namespace, nameof(WorkbookInputSheet));

    /// <summary>
    /// The texts for a file in which the table has a sheet of its own.
    /// </summary>
    /// <remarks>
    /// Two sheets never have the same name, for which Excel ignores the case.
    /// </remarks>
    /// <param name="tableSheetName">The name of the sheet with the table.</param>
    public static WorkbookInputSheet NextTo(string tableSheetName)
    {
        var name = TB("Inputs");
        if (!WorkbookSheetName.IsValid(name) || !WorkbookSheetName.IsValid($"{name} 2"))
            name = DEFAULT_NAME;

        return new(name.Equals(tableSheetName, StringComparison.OrdinalIgnoreCase) ? $"{name} 2" : name, TB("Name"), TB("Value"));
    }
}