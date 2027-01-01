namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// All interest rates above -100% at which a series of payments is worth nothing.
/// </summary>
/// <param name="Rates">The rates, the smallest one first. Empty when there is none.</param>
/// <param name="Doubts">The ranges where the search could not tell, the lowest one first.</param>
/// <param name="IsComplete">Whether the search looked everywhere. Otherwise, there may be further rates.</param>
public sealed record InterestRates(IReadOnlyList<InterestRate> Rates, IReadOnlyList<InterestRateDoubt> Doubts, bool IsComplete);