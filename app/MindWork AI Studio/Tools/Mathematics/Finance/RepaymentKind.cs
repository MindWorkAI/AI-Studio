namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// How the payments of a loan repay it.
/// </summary>
public enum RepaymentKind
{
    /// <summary>
    /// Every payment is the same, and the share of the repayment in it grows: an annuity loan, in Germany an Annuitätendarlehen.
    /// </summary>
    EQUAL_PAYMENTS,

    /// <summary>
    /// Every payment repays the same amount, and the interest falls: in Germany a Tilgungsdarlehen.
    /// </summary>
    EQUAL_PRINCIPAL,

    /// <summary>
    /// The payments cover the interest only, and the last one repays the loan: in Germany an endfälliges Darlehen.
    /// </summary>
    INTEREST_ONLY,
}