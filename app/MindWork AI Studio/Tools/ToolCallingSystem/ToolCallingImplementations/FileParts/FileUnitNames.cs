using AIStudio.Tools.FileReading;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileParts;

/// <summary>
/// Names the units of a file for the model.
/// </summary>
internal static class FileUnitNames
{
    /// <summary>
    /// The name of a unit in a text for the model, such as "page".
    /// </summary>
    /// <param name="unit">The unit, or null when it is unknown.</param>
    public static string UnitNameOf(FileReadUnit? unit) => unit switch
    {
        FileReadUnit.PAGE or FileReadUnit.ESTIMATED_PAGE => "page",
        FileReadUnit.SLIDE => "slide",
        FileReadUnit.ROW => "row",
        _ => "line"
    };

    /// <summary>
    /// The unit as the results of the tools name it, such as "estimated_page".
    /// </summary>
    /// <param name="unit">The unit.</param>
    public static string UnitIdOf(FileReadUnit unit) => unit.ToString().ToLowerInvariant();
}