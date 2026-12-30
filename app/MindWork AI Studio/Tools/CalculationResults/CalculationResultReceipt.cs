namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// What came of storing a calculation result.
/// </summary>
/// <param name="Result">The reference of the stored result, or null when it was not stored.</param>
/// <param name="Reason">Why it was not stored.</param>
public sealed record CalculationResultReceipt(StoredCalculationResult? Result, NotStoredReason Reason = NotStoredReason.NONE)
{
    /// <summary>
    /// The receipt for a result which was not stored.
    /// </summary>
    /// <param name="reason">Why it was not.</param>
    public static CalculationResultReceipt NotStored(NotStoredReason reason) => new(null, reason);
}