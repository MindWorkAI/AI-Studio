using AIStudio.Tools.Mathematics.Finance;

using PeterO.Numbers;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// Equal payments with an amount before and after them, such as a loan with a final payment, or a savings plan.
/// </summary>
/// <param name="Count">How many payments there are.</param>
/// <param name="Payment">Each payment: above 0 when it is received, and below 0 when it is paid.</param>
/// <param name="PresentValue">What is received or paid at the start, such as the loan amount; 0 for nothing.</param>
/// <param name="FutureValue">What is received or paid at the end of the last period, such as what was saved; 0 for nothing.</param>
/// <param name="Timing">When each payment is due within its period.</param>
internal sealed record EqualPayments(int Count, EDecimal Payment, EDecimal PresentValue, EDecimal FutureValue, PaymentTiming Timing)
{
    /// <summary>
    /// The same payments one period apart, where the first and the last one include the amounts at the start and at the end.
    /// </summary>
    public PaymentSeries ToSeries()
    {
        var isEarly = this.Timing is PaymentTiming.BEGINNING_OF_PERIOD;
        PaymentGroup[] groups =
        [
            new(isEarly ? this.PresentValue.Add(this.Payment) : this.PresentValue, 1, null),
            new(this.Payment, this.Count - 1, null),
            new(isEarly ? this.FutureValue : this.FutureValue.Add(this.Payment), 1, null),
        ];

        return new([..groups.Where(group => group.Count > 0)], null);
    }
}