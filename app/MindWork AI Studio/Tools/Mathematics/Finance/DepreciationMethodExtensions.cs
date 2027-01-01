namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// Names the methods of depreciation.
/// </summary>
public static class DepreciationMethodExtensions
{
    /// <param name="method">How an asset loses its value.</param>
    extension(DepreciationMethod method)
    {
        /// <summary>
        /// The name by which a model knows it, e.g., straight_line.
        /// </summary>
        public string Name => method switch
        {
            DepreciationMethod.STRAIGHT_LINE => "straight_line",
            DepreciationMethod.DECLINING_BALANCE => "declining_balance",
            DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE => "declining_balance_then_straight_line",
            DepreciationMethod.UNITS_OF_PRODUCTION => "units_of_production",
            _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Nobody named this method of depreciation."),
        };

        /// <summary>
        /// Whether the method takes a share of the book value, at first at least.
        /// </summary>
        public bool HasRate => method is DepreciationMethod.DECLINING_BALANCE or DepreciationMethod.DECLINING_BALANCE_THEN_STRAIGHT_LINE;
    }
}