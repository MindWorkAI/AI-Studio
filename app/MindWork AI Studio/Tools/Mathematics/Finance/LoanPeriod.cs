namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// One payment of a loan: a row of its repayment schedule.
/// </summary>
/// <param name="Number">The number of the payment, the first one being 1.</param>
/// <param name="OpeningBalance">What is owed right before the payment, without the interest due with it.</param>
/// <param name="Payment">What is paid, without the extra payment.</param>
/// <param name="Interest">The part of the payment which is interest.</param>
/// <param name="Principal">The part of the payment which repays the loan.</param>
/// <param name="ExtraPayment">What is repaid in addition, 0 for nothing.</param>
/// <param name="ClosingBalance">What is owed right after the payment.</param>
/// <typeparam name="T">The kind of number.</typeparam>
public sealed record LoanPeriod<T>(int Number, T OpeningBalance, T Payment, T Interest, T Principal, T ExtraPayment, T ClosingBalance);