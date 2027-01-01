using System.Globalization;
using System.Text.Json;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.Mathematics;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Reads the arguments of depreciation_schedule, and refuses an asset whose numbers do not fit together before anything is computed.
/// </summary>
internal static class DepreciationArguments
{
    public const string COST = "cost";
    public const string RESIDUAL_VALUE = "residual_value";
    public const string USEFUL_LIFE = "useful_life";
    public const string METHOD = "method";
    public const string MONTHS_IN_FIRST_YEAR = "months_in_first_year";
    public const string OUTPUTS = "outputs";
    public const string RATE = "rate";
    public const string TOTAL_OUTPUT = "total_output";
    public const string FIRST_YEAR = "first_year";

    private const int EARLIEST_YEAR = 1900;
    private const int LATEST_YEAR = 2200;

    private const int SHOWN_DIGITS = 15;

    /// <summary>
    /// By which part of a month a useful life may be off, so that 33.33 years are taken as 33 years and 4 months.
    /// </summary>
    private static readonly EDecimal TOLERANCE_IN_MONTHS = EDecimal.FromString("0.05");

    private static readonly Dictionary<string, DepreciationMethod> METHODS = Enum.GetValues<DepreciationMethod>().ToDictionary(method => method.Name, StringComparer.Ordinal);

    /// <summary>
    /// The methods of depreciation, as the model names them.
    /// </summary>
    public static readonly string[] METHOD_NAMES = [..METHODS.Keys];

    /// <summary>
    /// Reads the arguments.
    /// </summary>
    /// <param name="arguments">The arguments the model passed.</param>
    /// <returns>The asset.</returns>
    /// <exception cref="ArgumentException">An argument is missing, or the arguments do not fit each other.</exception>
    public static DepreciationRequest Read(JsonElement arguments)
    {
        var cost = NumberArgumentReader.ReadRequiredAmount(arguments, COST);
        var residualValue = NumberArgumentReader.ReadRequiredAmount(arguments, RESIDUAL_VALUE);
        var usefulLifeInMonths = ReadUsefulLife(arguments);
        var methodName = ToolArgumentReader.ReadRequiredChoice(arguments, METHOD, METHOD_NAMES);
        var method = METHODS[methodName];
        var monthsInFirstYear = ToolArgumentReader.ReadRequiredInt(arguments, MONTHS_IN_FIRST_YEAR, 1, DepreciationSchedule.MONTHS_PER_YEAR);
        var amounts = ScheduleAmounts.Read(arguments);
        amounts.Check(COST, cost);
        amounts.Check(RESIDUAL_VALUE, residualValue);
        if (cost.Sign <= 0)
            throw new ArgumentException($"Argument '{COST}' has to be above 0, but was {amounts.Write(cost)}.");

        if (residualValue.Sign < 0 || residualValue.CompareTo(cost) >= 0)
            throw new ArgumentException($"Argument '{RESIDUAL_VALUE}' has to be at least 0 and below the '{COST}' of {amounts.Write(cost)}, but was {amounts.Write(residualValue)}.");

        var rate = RateArguments.ReadOptional(arguments, RATE, $"when it follows from the '{RESIDUAL_VALUE}'");
        var totalOutput = NumberArgumentReader.ReadOptionalAmount(arguments, TOTAL_OUTPUT, $"when '{OUTPUTS}' has every year of the useful life");
        IReadOnlyList<EDecimal> outputs = ToolArgumentReader.TryGetArgument(arguments, OUTPUTS, out _) ? NumberArgumentReader.ReadRequiredAmounts(arguments, OUTPUTS) : [];
        var given = new OperationArguments(methodName, METHOD);
        given.RefuseUnused(RATE, rate, method.HasRate);
        given.RefuseUnused(TOTAL_OUTPUT, totalOutput, method is DepreciationMethod.UNITS_OF_PRODUCTION);
        given.Require(RATE, rate, method is DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE, "it is the share of the book value which a full year takes before the change");
        if (rate is not null && MathFormatting.TryReadDecimal(rate, out var number))
            CheckRate(number, message => new ArgumentException(message));

        if (method is DepreciationMethod.DECLINING_BALANCE && rate is null && residualValue.IsZero)
            throw new ArgumentException($"Without '{RATE}', the {METHOD} '{methodName}' needs a '{RESIDUAL_VALUE}' above 0, since the rate follows from it, and a declining balance never reaches 0.");

        CheckOutputs(outputs, totalOutput, method, methodName, usefulLifeInMonths, monthsInFirstYear);
        return new(cost, residualValue, usefulLifeInMonths, method, monthsInFirstYear, amounts)
        {
            Rate = rate,
            Outputs = outputs,
            TotalOutput = totalOutput ?? Sum(outputs),
            FirstYear = ToolArgumentReader.ReadOptionalInt(arguments, FIRST_YEAR, EARLIEST_YEAR, LATEST_YEAR, "when nobody named it"),
        };
    }

    /// <summary>
    /// Refuses a rate which takes nothing. RateArguments takes it, since an interest rate may be 0 or below.
    /// </summary>
    /// <param name="rate">The rate.</param>
    /// <param name="createException">Creates the exception from its message. Only the computation knows the value of a formula, and it refuses with an exception of its own.</param>
    public static void CheckRate(EDecimal rate, Func<string, Exception> createException)
    {
        if (rate.Sign <= 0)
            throw createException($"Argument '{RATE}' has to be above 0, but was {MathFormatting.FormatDecimal(rate, SHOWN_DIGITS)}.");
    }

    private static int ReadUsefulLife(JsonElement arguments)
    {
        var years = NumberArgumentReader.ReadRequiredAmount(arguments, USEFUL_LIFE);
        var months = years.Multiply(DepreciationSchedule.MONTHS_PER_YEAR);
        var wholeMonths = months.RoundToExponent(0, ERounding.HalfUp);
        if (wholeMonths.Sign <= 0 || years.CompareTo(MathLimits.MAX_USEFUL_LIFE) > 0)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{USEFUL_LIFE}' is a number of years from one month to {MathLimits.MAX_USEFUL_LIFE} years, but was {Show(years)}."));

        if (months.Subtract(wholeMonths).Abs().CompareTo(TOLERANCE_IN_MONTHS) > 0)
            throw new ArgumentException($"Argument '{USEFUL_LIFE}' was {Show(years)} years, which are {Show(months)} months, but it has to be a whole number of months, such as 8.5 for 8 years and 6 months.");

        return wholeMonths.ToInt32Checked();
    }

    private static void CheckOutputs(IReadOnlyList<EDecimal> outputs, EDecimal? totalOutput, DepreciationMethod method, string methodName, int usefulLifeInMonths, int monthsInFirstYear)
    {
        if (method is not DepreciationMethod.UNITS_OF_PRODUCTION)
        {
            if (outputs.Count > 0)
                throw new ArgumentException($"Argument '{OUTPUTS}' is not used by the {METHOD} '{methodName}'. It has to be an empty list.");

            return;
        }

        if (outputs.Count is 0)
            throw new ArgumentException($"Argument '{OUTPUTS}' is an empty list, but the {METHOD} '{methodName}' needs how much the asset was used in each year.");

        if (monthsInFirstYear is not DepreciationSchedule.MONTHS_PER_YEAR)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"With the {METHOD} '{methodName}', argument '{MONTHS_IN_FIRST_YEAR}' has to be {DepreciationSchedule.MONTHS_PER_YEAR}, but was {monthsInFirstYear}. The first value of '{OUTPUTS}' already says how much the first year takes."));

        if (outputs.Count * DepreciationSchedule.MONTHS_PER_YEAR >= usefulLifeInMonths + DepreciationSchedule.MONTHS_PER_YEAR)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Argument '{OUTPUTS}' has {outputs.Count} values, one for each year, which are more than the '{USEFUL_LIFE}' has years."));

        for (var index = 0; index < outputs.Count; index++)
        {
            if (outputs[index].Sign < 0)
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Every value of argument '{OUTPUTS}' has to be at least 0, but value {index + 1} was {Show(outputs[index])}."));
        }

        if (totalOutput is { Sign: <= 0 })
            throw new ArgumentException($"Argument '{TOTAL_OUTPUT}' has to be above 0, but was {Show(totalOutput)}.");

        if (totalOutput is null && Sum(outputs).IsZero)
            throw new ArgumentException($"Every value of argument '{OUTPUTS}' is 0, and '{TOTAL_OUTPUT}' is missing, so nothing says how much the asset can be used.");
    }

    private static EDecimal Sum(IReadOnlyList<EDecimal> outputs) => outputs.Aggregate(EDecimal.Zero, (sum, output) => sum.Add(output));

    private static string Show(EDecimal number) => MathFormatting.FormatDecimal(number, SHOWN_DIGITS);
}