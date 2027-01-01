using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// A payment of a series.
/// </summary>
/// <param name="Amount">How much is paid: above 0 what somebody receives, and below 0 what they pay. It keeps every digit, also those of an amount which was computed.</param>
/// <param name="Time">When it is paid, counted from the first payment in periods or in years.</param>
public sealed record CashFlow(EDecimal Amount, ERational Time);