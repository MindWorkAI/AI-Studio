namespace AIStudio.Tools.FileReading;

public static class FileReadUnitExtensions
{
    /// <param name="unit">What the units of a file count.</param>
    extension(FileReadUnit unit)
    {
        /// <summary>
        /// Gets a value indicating whether a part of the file can start at a unit, see FilePartRequest.From.
        /// </summary>
        /// <value>False for a file without units, such as a web page, whose parts start behind a number of characters.</value>
        public bool HasUnits => unit is not (FileReadUnit.CHARACTER or FileReadUnit.UNKNOWN);

        /// <summary>
        /// The unit the runtime names, such as "estimated_page".
        /// </summary>
        /// <param name="name">The name in the wire format of the runtime.</param>
        /// <returns>The unit, or UNKNOWN for a name this version does not know, e.g. from a newer runtime.</returns>
        public static FileReadUnit FromRuntimeName(string? name) => Enum.GetValues<FileReadUnit>().FirstOrDefault(known => known is not FileReadUnit.UNKNOWN && string.Equals(known.ToString(), name, StringComparison.OrdinalIgnoreCase));
    }
}