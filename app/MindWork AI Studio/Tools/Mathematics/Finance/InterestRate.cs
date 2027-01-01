using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// An interest rate at which a series of payments is worth nothing.
/// </summary>
/// <param name="Low">A number which is not above the rate, as a fraction per unit of time, e.g., 0.05 for 5%.</param>
/// <param name="High">A number which is not below the rate.</param>
/// <param name="Exact">The rate as a fraction, when it is one and the series is worth exactly 0 there; otherwise null.</param>
public sealed record InterestRate(EDecimal Low, EDecimal High, ERational? Exact);