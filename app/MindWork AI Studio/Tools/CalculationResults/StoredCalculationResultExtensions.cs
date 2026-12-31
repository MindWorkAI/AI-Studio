using AIStudio.Tools.PluginSystem;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Names stored calculation results for the user.
/// </summary>
public static class StoredCalculationResultExtensions
{
    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(StoredCalculationResultExtensions).Namespace, nameof(StoredCalculationResultExtensions));

    /// <param name="result">The stored result.</param>
    extension(StoredCalculationResult result)
    {
        /// <summary>
        /// The ID of the result, together with what it is, for the user.
        /// </summary>
        /// <remarks>
        /// The model reads StoredCalculationResult.DescriptionForModel instead, except in the summary of a compressed chat,
        /// which both of them read.
        /// </remarks>
        public string Description => result.Kind switch
        {
            CalculationResultKind.VECTOR => string.Format(TB("Stored result {0}: vector with {1} entries"), result.Id, ExactCount(result.RowCount)),
            CalculationResultKind.MATRIX => string.Format(TB("Stored result {0}: {1} × {2} matrix"), result.Id, ExactCount(result.RowCount), ExactCount(result.ColumnCount)),
            CalculationResultKind.TABLE => string.Format(TB("Stored result {0}: table with {1} rows and {2} columns"), result.Id, ExactCount(result.RowCount), ExactCount(result.ColumnCount)),
            _ => string.Format(TB("Stored result {0}"), result.Id),
        };

        /// <summary>
        /// The same for the user, where a heading says already that this is a stored result.
        /// </summary>
        public string ShortDescription => result.Kind switch
        {
            CalculationResultKind.VECTOR => string.Format(TB("{0}: vector with {1} entries"), result.Id, ExactCount(result.RowCount)),
            CalculationResultKind.MATRIX => string.Format(TB("{0}: {1} × {2} matrix"), result.Id, ExactCount(result.RowCount), ExactCount(result.ColumnCount)),
            CalculationResultKind.TABLE => string.Format(TB("{0}: table with {1} rows and {2} columns"), result.Id, ExactCount(result.RowCount), ExactCount(result.ColumnCount)),
            _ => result.Id,
        };
    }

    private static string ExactCount(int count) => count.ToString("N0", I18N.I.Culture);
}