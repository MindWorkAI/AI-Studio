using System.Globalization;

namespace AIStudio.Tools.ToolCallingSystem;

internal static class ToolSettingsValueParser
{
    public static int? ReadOptionalPositiveInt(IReadOnlyDictionary<string, string> settingsValues, string key) => ReadOptionalInt(settingsValues, key, minimum: 1);

    public static bool TryReadOptionalPositiveInt(
        IReadOnlyDictionary<string, string> settingsValues,
        string key,
        string invalidValueErrorFormat,
        out int? value,
        out string error) => TryReadOptionalInt(settingsValues, key, minimum: 1, invalidValueErrorFormat, out value, out error);

    public static bool TryReadBoundedOptionalPositiveInt(
        IReadOnlyDictionary<string, string> settingsValues,
        string key,
        int maximum,
        string invalidValueErrorFormat,
        string maximumErrorFormat,
        out int? value,
        out string error) => TryReadBoundedOptionalInt(settingsValues, key, minimum: 1, maximum, invalidValueErrorFormat, maximumErrorFormat, out value, out error);

    /// <summary>
    /// Reads an optional count which may be zero, such as a number of items where zero switches
    /// something off. Null when it is not set or cannot be read.
    /// </summary>
    public static int? ReadOptionalNonNegativeInt(IReadOnlyDictionary<string, string> settingsValues, string key) => ReadOptionalInt(settingsValues, key, minimum: 0);

    /// <summary>
    /// Checks an optional count which may be zero and has an upper bound, see <see cref="ReadOptionalNonNegativeInt"/>.
    /// </summary>
    /// <param name="settingsValues">The values of the tool settings.</param>
    /// <param name="key">The key of the setting to check.</param>
    /// <param name="maximum">The largest value allowed.</param>
    /// <param name="invalidValueErrorFormat">The error for a value which is no whole number of zero or more. Receives the key as {0}.</param>
    /// <param name="maximumErrorFormat">The error for a value above the maximum. Receives the key as {0} and the maximum as {1}.</param>
    /// <param name="error">The error when the value cannot be used; empty when it is not set or valid.</param>
    /// <returns>True when the setting is not set or holds a valid count.</returns>
    public static bool TryReadBoundedOptionalNonNegativeInt(
        IReadOnlyDictionary<string, string> settingsValues,
        string key,
        int maximum,
        string invalidValueErrorFormat,
        string maximumErrorFormat,
        out string error) => TryReadBoundedOptionalInt(settingsValues, key, minimum: 0, maximum, invalidValueErrorFormat, maximumErrorFormat, out _, out error);

    private static int? ReadOptionalInt(IReadOnlyDictionary<string, string> settingsValues, string key, int minimum)
    {
        if (!settingsValues.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
            return null;

        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedValue) && parsedValue >= minimum ? parsedValue : null;
    }

    private static bool TryReadOptionalInt(
        IReadOnlyDictionary<string, string> settingsValues,
        string key,
        int minimum,
        string invalidValueErrorFormat,
        out int? value,
        out string error)
    {
        value = null;
        error = string.Empty;

        if (!settingsValues.TryGetValue(key, out var rawValue) || string.IsNullOrWhiteSpace(rawValue))
            return true;

        if (int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedValue) && parsedValue >= minimum)
        {
            value = parsedValue;
            return true;
        }

        error = string.Format(invalidValueErrorFormat, key);
        return false;
    }

    private static bool TryReadBoundedOptionalInt(
        IReadOnlyDictionary<string, string> settingsValues,
        string key,
        int minimum,
        int maximum,
        string invalidValueErrorFormat,
        string maximumErrorFormat,
        out int? value,
        out string error)
    {
        if (!TryReadOptionalInt(settingsValues, key, minimum, invalidValueErrorFormat, out value, out error))
            return false;

        if (value is null || value <= maximum)
            return true;

        error = string.Format(maximumErrorFormat, key, maximum);
        return false;
    }

    /// <summary>
    /// Checks that a stored value is one the option source still offers.
    /// </summary>
    /// <remarks>
    /// An empty value passes: whether the field may be empty is decided by the settings schema's
    /// required list, which the tool settings service checks before this method runs.<br/><br/>
    /// The error text comes from the caller, like the other checks here, so that it is translated
    /// in the tool which reports it. It receives the key as {0} and the stored value as {1}.
    /// </remarks>
    public static bool TryValidateOptionValue(IReadOnlyDictionary<string, string> settingsValues, string key, string optionSource, string invalidValueErrorFormat, out string error)
    {
        error = string.Empty;
        var value = settingsValues.GetValueOrDefault(key);
        if (string.IsNullOrWhiteSpace(value) || ToolSettingsOptionSources.GetValues(optionSource).Contains(value))
            return true;

        error = string.Format(invalidValueErrorFormat, key, value);
        return false;
    }

    /// <summary>
    /// Reads a list of excluded files and folders, see ToolSettingsFieldDefinition.IsFileExclusionList.
    /// </summary>
    /// <remarks>
    /// A list which was never set is the default of the tool. A list saved empty, by the user or
    /// by an organization, excludes nothing; it never falls back to the default.
    /// </remarks>
    /// <param name="settingsValues">The values of the settings, as the tool settings service reads them.</param>
    /// <param name="key">The name of the field.</param>
    /// <param name="defaultValue">The default list of the tool.</param>
    /// <returns>The parsed list, see FileExclusions.Parse.</returns>
    public static string[] ReadFileExclusions(IReadOnlyDictionary<string, string> settingsValues, string key, string defaultValue) =>
        FileExclusions.Parse(settingsValues.TryGetValue(key, out var value) ? value : defaultValue);

    /// <summary>
    /// Reads a list of folders, see ToolSettingsFieldDefinition.IsFolderList.
    /// </summary>
    /// <remarks>
    /// A list which was never set is the default of the tool. A list saved empty, by the user or by an
    /// organization, names no folder; it never falls back to the default. The entries keep their placeholders,
    /// such as ~ or %USERPROFILE%: FolderList.Resolve finds the folders they name on this computer.
    /// </remarks>
    /// <param name="settingsValues">The values of the settings, as the tool settings service reads them.</param>
    /// <param name="key">The name of the field.</param>
    /// <param name="defaultValue">The default list of the tool.</param>
    /// <returns>The entries of the list, see FolderList.Parse.</returns>
    public static string[] ReadFolderList(IReadOnlyDictionary<string, string> settingsValues, string key, string defaultValue) =>
        FolderList.Parse(settingsValues.TryGetValue(key, out var value) ? value : defaultValue);
}
