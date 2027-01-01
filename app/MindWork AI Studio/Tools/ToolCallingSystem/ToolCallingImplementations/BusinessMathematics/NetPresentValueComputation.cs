using System.Text.Json.Nodes;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.Finance;
using AIStudio.Tools.Mathematics.Formulas;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Computes what cash flows are worth at the start, at a given discount rate.
/// </summary>
/// <param name="request">The computation, which has a discount rate.</param>
/// <param name="token">The cancellation token of the computation.</param>
internal sealed class NetPresentValueComputation(FinancialRequest request, CancellationToken token)
{
    private const int MAX_DIGITS = 15;

    /// <summary>
    /// Computes the value and checks it.
    /// </summary>
    /// <returns>The result for the model.</returns>
    public JsonObject Compute()
    {
        var rate = RateArguments.Evaluate(request.DiscountRate!, FinancialArguments.DISCOUNT_RATE, token);
        var flows = request.ToCashFlows();
        var value = new PresentValue(flows, token).At(rate);
        var digits = value.CountDigits(MAX_DIGITS);

        var result = FinancialAnswer.Describe(request);
        result["discount_rate"] = MathFormatting.FormatDecimal(rate, MAX_DIGITS);
        result["net_present_value"] = digits is 0 ? "0" : MathFormatting.FormatDecimal(value.Value, digits);
        if (digits > 0)
            result["digits"] = digits;

        var hasDates = request.Payments.FirstDate is not null;
        result["formula"] = FormulaWriter.WriteReference(hasDates ? InvestmentFormulas.NET_PRESENT_VALUE_OF_DATES : InvestmentFormulas.NET_PRESENT_VALUE);
        result["assumptions"] = FinancialAnswer.Write(request.Payments.FirstDate is { } first
            ? [$"Every cash flow is discounted to the date of the first one, {FinancialAnswer.Write(first)}.", "The discount rate is an effective rate per year."]
            : ["The first cash flow is due at the start and is not discounted, and each further one is due one period after the one before.", "The discount rate counts per period."]);

        var verification = PresentValueCheck.Confirms(flows, rate, value.Value) ? SymbolicVerification.PASSED : SymbolicVerification.FAILED;
        result["verification"] = verification.ResultName;
        return result;
    }
}