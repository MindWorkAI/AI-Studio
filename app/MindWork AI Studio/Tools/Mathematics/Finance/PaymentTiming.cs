namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// When a payment is due within its period.
/// </summary>
public enum PaymentTiming
{
    /// <summary>
    /// Each payment is due at the end of its period, as for nearly every loan.
    /// </summary>
    END_OF_PERIOD = 0,

    /// <summary>
    /// Each payment is due at the beginning of its period, as for a rent, a lease, and many savings plans.
    /// </summary>
    BEGINNING_OF_PERIOD,
}