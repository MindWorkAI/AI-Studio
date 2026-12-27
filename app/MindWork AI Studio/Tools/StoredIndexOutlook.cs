using AIStudio.Settings;

namespace AIStudio.Tools;

/// <summary>
/// What becomes of the stored indexes of the data sources an edit concerns, for the question before it is saved.
/// </summary>
/// <remarks>
/// A data source whose stored index the new embedding provider keeps appears in neither list, cf.
/// DataSourceReindexWarning.Sort.
/// </remarks>
/// <param name="Lost">The data sources whose prepared documents are thrown away.</param>
/// <param name="Uncompared">The data sources which the new embedding provider might keep, but which could not be compared with it.</param>
/// <param name="LostAfterComparison">How many of the lost data sources were compared with the new embedding provider and differ.</param>
internal sealed record StoredIndexOutlook(IReadOnlyList<IDataSourceBase> Lost, IReadOnlyList<IDataSourceBase> Uncompared, int LostAfterComparison)
{
    /// <summary>
    /// Whether nothing is lost or uncertain, so that nothing needs asking.
    /// </summary>
    public bool AsksNothing => this.Lost.Count == 0 && this.Uncompared.Count == 0;
}