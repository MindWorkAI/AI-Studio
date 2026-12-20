using System.Globalization;

namespace AIStudio.Tools.Word;

/// <summary>
/// Reads and writes the whole numbers which a Word document keeps as text, e.g., indentations and spacings in
/// twentieths of a point or font sizes in half points.
/// </summary>
/// <remarks>
/// The numbers follow the rules of XML, whatever the region settings of the computer: some cultures, e.g., sv-SE,
/// write a negative number with the minus sign of Unicode, which Word does not read.
/// </remarks>
internal static class WordNumbers
{
    /// <summary>
    /// Reads a whole number of the document.
    /// </summary>
    /// <param name="value">The text of the number; null when the document states none.</param>
    /// <param name="number">The number; 0 when the text holds none.</param>
    /// <returns>Whether the text holds a number.</returns>
    public static bool TryRead(string? value, out int number) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);

    /// <summary>
    /// Reads a whole number of the document.
    /// </summary>
    /// <param name="value">The text of the number; null when the document states none.</param>
    /// <returns>The number; null when the text holds none.</returns>
    public static int? Read(string? value) => TryRead(value, out var number) ? number : null;

    /// <summary>
    /// Writes a whole number for the document.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The text of the number.</returns>
    public static string Write(int number) => number.ToString(CultureInfo.InvariantCulture);
}