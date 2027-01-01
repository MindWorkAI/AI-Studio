using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// The payments of one year of a repayment schedule, added up.
/// </summary>
/// <param name="Year">The year, either of the calendar or of the loan, whose first one is 1.</param>
/// <param name="Payments">What is paid, without extra payments.</param>
/// <param name="Interest">The interest.</param>
/// <param name="Principal">What the payments repay, without extra payments.</param>
/// <param name="ExtraPayments">What is repaid in addition.</param>
/// <param name="ClosingBalance">What is owed right after the last payment of the year.</param>
public sealed record RepaymentYear(int Year, EDecimal Payments, EDecimal Interest, EDecimal Principal, EDecimal ExtraPayments, EDecimal ClosingBalance);