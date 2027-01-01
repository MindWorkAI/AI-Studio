using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.Mathematics;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// How a tool which computes a schedule rounds and writes its amounts.
/// </summary>
/// <param name="Money">The currency.</param>
/// <param name="IsRounded">Whether every amount is rounded to the smallest unit of the currency.</param>
internal sealed record ScheduleAmounts(MoneyFormat Money, bool IsRounded)
{
    public const string ROUNDING = "rounding";
    public const string CURRENCY = "currency";

    private const string NO_ROUNDING = "none";

    private const string ROUNDING_TO_CENTS = "cents";

    /// <summary>
    /// How many digits an amount has when nothing is rounded.
    /// </summary>
    private const int DIGITS = 15;

    /// <summary>
    /// Enough digits for every rounded amount, and for the sums of them.
    /// </summary>
    private const int DIGITS_OF_ROUNDED_AMOUNTS = 40;

    /// <summary>
    /// The ways to round, as the model names them.
    /// </summary>
    public static readonly string[] ROUNDING_NAMES = [ROUNDING_TO_CENTS, NO_ROUNDING];

    /// <summary>
    /// The name of the way to round, as the model uses it.
    /// </summary>
    public string RoundingName => this.IsRounded ? ROUNDING_TO_CENTS : NO_ROUNDING;

    /// <summary>
    /// How many decimal places every amount is rounded to; null when nothing is rounded.
    /// </summary>
    public int? Decimals => this.IsRounded ? this.Money.Decimals : null;

    /// <summary>
    /// What the model and the user have to know about the rounding.
    /// </summary>
    public string Assumption => this.Decimals switch
    {
        null => "No amount is rounded, so amounts which somebody rounded in every step differ a little.",
        0 => "Every amount is rounded to a whole number, where 5 is rounded up.",
        var decimals => string.Create(CultureInfo.InvariantCulture, $"Every amount is rounded to {decimals} decimal places, where 5 is rounded up."),
    };

    /// <summary>
    /// Reads the arguments for the rounding and the currency.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <returns>How to round and write the amounts.</returns>
    /// <exception cref="ArgumentException">The model did not say whether to round, or named something else than a currency.</exception>
    public static ScheduleAmounts Read(JsonElement arguments) => new(MoneyFormat.Read(arguments, CURRENCY), ToolArgumentReader.ReadRequiredChoice(arguments, ROUNDING, ROUNDING_NAMES) is ROUNDING_TO_CENTS);

    /// <summary>
    /// Refuses an amount which nobody could pay when everything is rounded, such as 916.6667.
    /// </summary>
    /// <param name="argument">The name of its argument.</param>
    /// <param name="amount">The amount; null for one which the model left out.</param>
    /// <exception cref="ArgumentException">The amount has more decimal places than the currency.</exception>
    public void Check(string argument, EDecimal? amount)
    {
        if (amount is not null && this.IsRounded && !this.Money.HasOnlyWholeUnits(amount))
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{argument}' has the amount {this.Write(amount)}, but with the {ROUNDING} '{ROUNDING_TO_CENTS}', an amount{(this.Money.Currency is null ? string.Empty : $" in {this.Money.Currency}")} has at most {this.Money.Decimals} decimal places."));
    }

    /// <summary>
    /// Writes an amount for the result and for a cell of the table.
    /// </summary>
    /// <param name="amount">The amount.</param>
    public string Write(EDecimal amount) => MathFormatting.FormatDecimal(amount, this.IsRounded ? DIGITS_OF_ROUNDED_AMOUNTS : DIGITS);
}