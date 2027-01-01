namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Names the two times at which payments are due.
/// </summary>
public static class PaymentTimingExtensions
{
    /// <param name="timing">When payments are due.</param>
    extension(PaymentTiming timing)
    {
        /// <summary>
        /// The name by which a model chooses the time.
        /// </summary>
        public string Name => timing switch
        {
            PaymentTiming.END_OF_PERIOD => "end_of_period",
            PaymentTiming.BEGINNING_OF_PERIOD => "beginning_of_period",
            _ => throw new ArgumentOutOfRangeException(nameof(timing), timing, "Nobody named this time."),
        };
    }
}