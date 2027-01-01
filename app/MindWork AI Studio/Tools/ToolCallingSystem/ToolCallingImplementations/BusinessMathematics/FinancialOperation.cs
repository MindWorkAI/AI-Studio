namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.BusinessMathematics;

/// <summary>
/// What financial_mathematics does, see FinancialArguments for the arguments of each operation.
/// </summary>
public enum FinancialOperation
{
    /// <summary>
    /// What cash flows are worth at the start, at a given discount rate.
    /// </summary>
    NET_PRESENT_VALUE = 0,

    /// <summary>
    /// Every rate at which cash flows are worth nothing.
    /// </summary>
    INTERNAL_RATE_OF_RETURN,

    /// <summary>
    /// The interest rate of equal payments, such as those of a loan.
    /// </summary>
    INTEREST_RATE,

    /// <summary>
    /// The effective annual rate of a credit as the law of the European Union defines it, in Germany the effektiver Jahreszins.
    /// </summary>
    ANNUAL_PERCENTAGE_RATE,
}