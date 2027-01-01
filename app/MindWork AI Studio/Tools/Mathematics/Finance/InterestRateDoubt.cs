using PeterO.Numbers;

namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// A narrow range in which the value of a series comes so close to 0 that nobody can tell how many interest rates it holds.
/// </summary>
/// <param name="Low">Where the range begins.</param>
/// <param name="High">Where the range ends.</param>
/// <param name="HasRate">Whether it holds a rate for certain which InterestRates.Rates does not name, since the value has another sign at each end.</param>
public sealed record InterestRateDoubt(EDecimal Low, EDecimal High, bool HasRate);