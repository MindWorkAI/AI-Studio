using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AIStudio.Tools.Tables;

/// <summary>
/// How a spreadsheet shows a number: with how many decimals, and as what, such as a share or an amount of money.
/// </summary>
/// <remarks>
/// A format is written the way an Excel file holds it, which is the same in every language: the spreadsheet shows the
/// number with the separators of the language of the user. Excel knows many more formats, such as those with colors and
/// conditions, but calls the whole file damaged when it cannot read one. So only the ones TryRead knows are taken.<br/><br/>
///
/// A format never changes a number: the cell keeps all of its digits, and the formulas compute with them.
/// </remarks>
internal sealed partial record TableNumberFormat
{
    /// <summary>
    /// From here on, a number with the digits which Excel keeps has no decimals.
    /// </summary>
    private const double FIRST_NUMBER_WITHOUT_DECIMALS = 1E15;

    /// <summary>
    /// The part which shows the digits, e.g., #,##0.00 or 0.0%. .NET reads it as Excel does.
    /// </summary>
    private readonly string digits;

    /// <summary>
    /// What stands before the digits, e.g., a currency.
    /// </summary>
    private readonly string prefix;

    /// <summary>
    /// What stands behind the digits, e.g., a space and a currency.
    /// </summary>
    private readonly string suffix;

    /// <summary>
    /// How many decimals of the number itself the user sees, which are two more than those of its percentage; null when
    /// that depends on the size of the number.
    /// </summary>
    private readonly int? decimals;

    private TableNumberFormat(string digits, string prefix, string suffix, int? decimals)
    {
        this.digits = digits;
        this.prefix = prefix;
        this.suffix = suffix;
        this.decimals = decimals;
    }

    /// <summary>
    /// The format as an Excel file holds it.
    /// </summary>
    public string Code => $"{Quote(this.prefix)}{this.digits}{Quote(this.suffix)}";

    /// <summary>
    /// Reads a format which somebody else wrote, such as a model.
    /// </summary>
    /// <remarks>
    /// It is 0 or #,##0 with up to ten decimals. A percent sign may follow, or E+00 when it begins with 0. Or a currency
    /// stands before or behind it: its sign, or its code of three letters in quotes, without which Excel would take a
    /// letter for a part of the format.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="format">The format.</param>
    /// <returns>Whether the text is such a format.</returns>
    public static bool TryRead(string text, [NotNullWhen(true)] out TableNumberFormat? format)
    {
        format = null;
        var match = Format().Match(text.Trim());
        if (!match.Success)
            return false;

        var digits = match.Groups["digits"].Value;
        var decimals = match.Groups["decimals"].Length;
        var prefix = match.Groups["prefix"].Value.Replace("\"", string.Empty);
        var suffix = match.Groups["suffix"].Value.Replace("\"", string.Empty);
        if (prefix.Length > 0 && match.Groups["end"].Length > 0)
            return false;

        if (match.Groups["exponent"].Success)
        {
            if (digits.StartsWith('#'))
                return false;

            format = new($"{digits}E+00", string.Empty, string.Empty, null);
            return true;
        }

        format = match.Groups["percent"].Success ? new($"{digits}%", string.Empty, string.Empty, decimals + 2) : new(digits, prefix, suffix, decimals);
        return true;
    }

    /// <summary>
    /// The text a spreadsheet shows for a number, with the separators of US English.
    /// </summary>
    /// <param name="number">The number.</param>
    public string Show(double number) => $"{this.prefix}{number.ToString(this.digits, CultureInfo.InvariantCulture)}{this.suffix}";

    /// <summary>
    /// Rounds a computed number to the decimals which the user sees, for a place which shows it without the format.
    /// </summary>
    /// <remarks>
    /// Rounded as a decimal, as Excel does: 1.005 becomes 1.01, although the double behind it is a little smaller.
    /// </remarks>
    /// <param name="number">The number.</param>
    /// <returns>The number in the form TableCells gives it.</returns>
    public string Round(double number)
    {
        if (this.decimals is not { } places || Math.Abs(number) >= FIRST_NUMBER_WITHOUT_DECIMALS)
            return WorkbookCells.RoundedTextOf(number);

        var rounded = Math.Round((decimal)number, places, MidpointRounding.AwayFromZero);
        return (rounded == 0 ? 0m : rounded).ToString($"F{places}", CultureInfo.InvariantCulture);
    }

    private static string Quote(string text) => text.Length == 0 ? string.Empty : $"\"{text}\"";

    // \p{Sc} is the sign of a currency, and \p{Zs} a space of any width:
    [GeneratedRegex("""^(?<prefix>(?:\p{Sc}|"\p{Sc}"|"[A-Z]{3}")\p{Zs}?)?(?<digits>(?:0|\#,\#\#0)(?:\.(?<decimals>0{1,10}))?)(?<end>(?<percent>%)|(?<exponent>E\+00)|(?<suffix>\p{Zs}?(?:\p{Sc}|"\p{Sc}"|"[A-Z]{3}")))?\z""", RegexOptions.CultureInvariant)]
    private static partial Regex Format();
}