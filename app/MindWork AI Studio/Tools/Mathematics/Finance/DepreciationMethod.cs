namespace AIStudio.Tools.Mathematics.Finance;

/// <summary>
/// How an asset loses its value over the years.
/// </summary>
public enum DepreciationMethod
{
    /// <summary>
    /// Every full year takes the same amount.
    /// </summary>
    STRAIGHT_LINE = 0,

    /// <summary>
    /// Every full year takes the same share of the book value which is left, so the amounts fall.
    /// </summary>
    DECLINING_BALANCE,

    /// <summary>
    /// As DECLINING_BALANCE, until spreading the rest evenly over the remaining years takes more.
    /// </summary>
    DECLINING_BALANCE_THEN_STRAIGHT_LINE,

    /// <summary>
    /// Every year takes as much as the asset was used.
    /// </summary>
    UNITS_OF_PRODUCTION,
}