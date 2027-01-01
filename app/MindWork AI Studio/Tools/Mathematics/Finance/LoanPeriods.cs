namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Splits the payments of a loan into interest and repayment, one after the other.
/// </summary>
/// <remarks>
/// It takes any kind of number, so that a test proves with symbols that the balance is the one of the formula book.
/// </remarks>
/// <param name="add">Adds two numbers.</param>
/// <param name="subtract">Subtracts the second number from the first.</param>
/// <typeparam name="T">The kind of number.</typeparam>
internal sealed class LoanPeriods<T>(Func<T, T, T> add, Func<T, T, T> subtract)
{
    /// <summary>
    /// A payment whose amount is known: what it leaves after the interest repays the loan.
    /// </summary>
    /// <param name="number">The number of the payment.</param>
    /// <param name="openingBalance">What is owed right before it.</param>
    /// <param name="interest">The interest due with it.</param>
    /// <param name="payment">The amount of the payment.</param>
    /// <param name="extraPayment">What is repaid in addition.</param>
    public LoanPeriod<T> WithPayment(int number, T openingBalance, T interest, T payment, T extraPayment) => this.With(number, openingBalance, payment, interest, subtract(payment, interest), extraPayment);

    /// <summary>
    /// A payment whose repayment is known: the interest comes on top of it.
    /// </summary>
    /// <param name="number">The number of the payment.</param>
    /// <param name="openingBalance">What is owed right before it.</param>
    /// <param name="interest">The interest due with it.</param>
    /// <param name="principal">What the payment repays.</param>
    /// <param name="extraPayment">What is repaid in addition.</param>
    public LoanPeriod<T> WithPrincipal(int number, T openingBalance, T interest, T principal, T extraPayment) => this.With(number, openingBalance, add(interest, principal), interest, principal, extraPayment);

    private LoanPeriod<T> With(int number, T openingBalance, T payment, T interest, T principal, T extraPayment) => new(number, openingBalance, payment, interest, principal, extraPayment, subtract(subtract(openingBalance, principal), extraPayment));
}