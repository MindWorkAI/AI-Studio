using System.Globalization;
using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Writes what the results of the operations of financial_mathematics have in common.
/// </summary>
internal static class FinancialAnswer
{
    /// <summary>
    /// How many digits of a sum are written, more than any sum of the amounts has which people deal with.
    /// </summary>
    private const int DIGITS_OF_SUM = 40;

    /// <summary>
    /// Repeats what was computed with, so that a model notices a wrong number of payments.
    /// </summary>
    /// <param name="request">The computation.</param>
    /// <returns>The beginning of the result.</returns>
    public static JsonObject Describe(FinancialRequest request)
    {
        if (request.EqualPayments is { } payments)
            return new()
            {
                ["operation"] = FinancialArguments.NameOf(request.Operation),
                ["number_of_payments"] = payments.Count,
                ["payment"] = MathFormatting.FormatDecimal(payments.Payment, DIGITS_OF_SUM),
                ["present_value"] = MathFormatting.FormatDecimal(payments.PresentValue, DIGITS_OF_SUM),
                ["future_value"] = MathFormatting.FormatDecimal(payments.FutureValue, DIGITS_OF_SUM),
                ["payment_timing"] = payments.Timing.Name,
            };

        var result = new JsonObject
        {
            ["operation"] = FinancialArguments.NameOf(request.Operation),
            ["number_of_cash_flows"] = request.Payments.Count,
            ["sum_of_cash_flows"] = MathFormatting.FormatDecimal(request.Payments.Total, DIGITS_OF_SUM),
        };

        if (request.Payments is { FirstDate: { } first, LastDate: { } last })
        {
            result["first_date"] = Write(first);
            result["last_date"] = Write(last);
        }

        if (request.DayCount is { } convention)
            result["day_count"] = convention.Name;

        return result;
    }

    /// <summary>
    /// A date, as the arguments have it.
    /// </summary>
    /// <param name="date">The date.</param>
    public static string Write(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Writes sentences as a list.
    /// </summary>
    /// <param name="sentences">The sentences.</param>
    public static JsonArray Write(IEnumerable<string> sentences) => new([..sentences.Select(sentence => JsonValue.Create(sentence))]);
}