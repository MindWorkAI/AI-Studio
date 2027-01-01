namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Names the ways in which a loan is repaid.
/// </summary>
public static class RepaymentKindExtensions
{
    /// <param name="kind">How the payments of a loan repay it.</param>
    extension(RepaymentKind kind)
    {
        /// <summary>
        /// The name by which a model knows it, e.g., equal_payments.
        /// </summary>
        public string Name => kind switch
        {
            RepaymentKind.EQUAL_PAYMENTS => "equal_payments",
            RepaymentKind.EQUAL_PRINCIPAL => "equal_principal",
            RepaymentKind.INTEREST_ONLY => "interest_only",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Nobody named this kind of repayment."),
        };
    }
}
