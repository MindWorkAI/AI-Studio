using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.Tables;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// How amounts of money are shown and rounded: in which currency, and with how many decimal places.
/// </summary>
/// <remarks>
/// The currency stands in the number format of a column, so its cells stay numbers which a spreadsheet computes with.
/// </remarks>
internal sealed record MoneyFormat
{
    private const int USUAL_DECIMALS = 2;

    private const int LENGTH_OF_CODE = 3;

    /// <summary>
    /// The currencies whose smallest unit is not a hundredth.
    /// </summary>
    /// <remarks>
    /// Taken from the list of ISO 4217 of 2026-09-17, which SIX publishes as
    /// https://www.six-group.com/dam/download/financial-information/data-center/iso-currrency/lists/list-one.xml.
    /// </remarks>
    private static readonly FrozenDictionary<string, int> OTHER_DECIMALS = new Dictionary<int, string[]>
    {
        [0] = ["BIF", "CLP", "DJF", "GNF", "ISK", "JPY", "KMF", "KRW", "PYG", "RWF", "UGX", "UYI", "VND", "VUV", "XAF", "XOF", "XPF"],
        [3] = ["BHD", "IQD", "JOD", "KWD", "LYD", "OMR", "TND"],
        [4] = ["CLF", "UYW"],
    }.SelectMany(pair => pair.Value, (pair, code) => KeyValuePair.Create(code, pair.Key)).ToFrozenDictionary(StringComparer.Ordinal);

    private MoneyFormat(string? code)
    {
        this.Currency = code;
        this.Decimals = code is null ? USUAL_DECIMALS : OTHER_DECIMALS.GetValueOrDefault(code, USUAL_DECIMALS);

        var digits = this.Decimals is 0 ? "#,##0" : $"#,##0.{new string('0', this.Decimals)}";
        var text = code switch
        {
            null => digits,
            "EUR" => $"{digits} €",
            "USD" => $"${digits}",
            "GBP" => $"£{digits}",
            "JPY" => $"¥{digits}",
            _ => $"{digits} \"{code}\"",
        };

        this.ColumnFormat = TableNumberFormat.TryRead(text, out var format) ? format : throw new InvalidOperationException($"The currency {code} has no number format.");
    }

    /// <summary>
    /// The code of the currency, such as EUR, or null when nobody named it.
    /// </summary>
    public string? Currency { get; }

    /// <summary>
    /// How many decimal places the smallest unit of the currency has, e.g., 2 for cents.
    /// </summary>
    public int Decimals { get; }

    /// <summary>
    /// How a column of a table shows the amounts.
    /// </summary>
    public TableNumberFormat ColumnFormat { get; }

    /// <summary>
    /// Reads the currency which a model may leave out.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <param name="argument">The name of the argument.</param>
    /// <returns>The format; without a currency when the model left it out.</returns>
    /// <exception cref="ArgumentException">The argument is anything but a code of three letters, such as the sign of a currency.</exception>
    public static MoneyFormat Read(JsonElement arguments, string argument)
    {
        if (!ToolArgumentReader.TryGetArgument(arguments, argument, out var value))
            return new((string?)null);

        return ToolArgumentReader.TryGetText(value, out var text) && text.Trim().ToUpperInvariant() is { Length: LENGTH_OF_CODE } code && code.All(char.IsAsciiLetterUpper)
            ? new(code)
            : throw new ArgumentException($"Argument '{argument}' must be the code of a currency, which has three letters, such as EUR, but was {ToolArgumentReader.Echo(value)}. Leave it out when nobody named the currency.");
    }

    /// <summary>
    /// An amount with its currency and all of its digits, the way the language in use writes it.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <param name="culture">The culture of the language in use.</param>
    public string Show(EDecimal amount, CultureInfo culture)
    {
        if (this.HasOnlyWholeUnits(amount) && this.ColumnFormat.Show(amount.ToString(), culture) is { } text)
            return text;

        var digits = ShowNumber(amount, culture);
        return this.Currency is null ? digits : $"{digits} {this.Currency}";
    }

    /// <summary>
    /// A number with all of its digits and without a currency, the way the language in use writes it.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <param name="culture">The culture of the language in use.</param>
    public static string ShowNumber(EDecimal number, CultureInfo culture) => number.ToDecimal().ToString("#,##0.############", culture);

    /// <summary>
    /// Whether an amount has no more decimal places than the smallest unit of the currency.
    /// </summary>
    /// <param name="amount">The amount, without zeros at its end.</param>
    public bool HasOnlyWholeUnits(EDecimal amount) => amount.Exponent.CompareTo(-this.Decimals) >= 0;
}
