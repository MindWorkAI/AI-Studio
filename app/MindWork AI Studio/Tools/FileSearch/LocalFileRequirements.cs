using System.Text;

using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.RAG;

namespace AIStudio.Tools.FileSearch;

/// <summary>
/// What a file on the computer of the user demands of a chat, because it lies in local data sources.
/// </summary>
/// <remarks>
/// A folder or a file which the user added as a local data source carries a provider confidence and an outbound data
/// restriction of its own. The Files tools reach the same files on another way, so a file demands what its data sources
/// demand of Semantic Search, through DataSourceRequirements.Of: otherwise, finding or reading it would show a provider
/// what its data source keeps from that provider. Of several data sources, e.g., nested folders, the strictest wins.<br/><br/>
/// A folder data source counts for every file below its folder, whatever its file patterns and its choice of subfolders
/// take in: its level says how far the user trusts providers with the folder, while the patterns only decide what the
/// index takes. Paths compare as the file system compares them, see PathTools.COMPARISON, in the composed form (NFC),
/// once as written and once with their links resolved, so that no link leads around a data source. Create one for each
/// call of a tool, since the data sources and the links may change meanwhile.
/// </remarks>
internal sealed class LocalFileRequirements
{
    private readonly IReadOnlyList<LocalDataSourcePlace> places;
    private readonly OutboundDataRestriction organizationMinimum;

    private LocalFileRequirements(IReadOnlyList<LocalDataSourcePlace> places, OutboundDataRestriction organizationMinimum)
    {
        this.places = places;
        this.organizationMinimum = organizationMinimum;
    }

    /// <summary>
    /// Prepares the comparison with the local data sources of the user, as the settings list them right now.
    /// </summary>
    /// <param name="configuration">The settings.</param>
    public static LocalFileRequirements Create(Data configuration) => Create(configuration.DataSources, configuration.DataSourceSecurity.MinimumOutboundDataRestriction);

    /// <summary>
    /// Prepares the comparison with the local data sources of the user.
    /// </summary>
    /// <remarks>
    /// A data source without a path names no place on this computer and demands nothing, nor does any data source
    /// which is not local, such as a mailbox or an ERI server.
    /// </remarks>
    /// <param name="dataSources">All data sources of the user; only the local ones count.</param>
    /// <param name="organizationMinimum">The least strict outbound data restriction the organization allows, see DataSourceSecuritySettings.MinimumOutboundDataRestriction.</param>
    public static LocalFileRequirements Create(IEnumerable<IDataSource> dataSources, OutboundDataRestriction organizationMinimum)
    {
        var places = new List<LocalDataSourcePlace>();
        foreach (var dataSource in dataSources)
        {
            string path;
            bool isFolder;
            switch (dataSource)
            {
                case DataSourceLocalDirectory directory:
                    path = directory.Path;
                    isFolder = true;
                    break;

                case DataSourceLocalFile file:
                    path = file.FilePath;
                    isFolder = false;
                    break;

                default:
                    continue;
            }

            if (string.IsNullOrWhiteSpace(path) || !TryGetFullPath(path, out var fullPath))
                continue;

            places.Add(new LocalDataSourcePlace(dataSource, isFolder, fullPath, Compose(PathTools.ResolveLinks(fullPath))));
        }

        return new LocalFileRequirements(places, organizationMinimum);
    }

    /// <summary>
    /// What files demand of the chat once their names or their contents reached the model.
    /// </summary>
    /// <param name="filePaths">The full paths of the files, usually a single one.</param>
    /// <returns>What their data sources demand; DataSourceRequirements.NONE when they lie in none.</returns>
    public DataSourceRequirements Of(params IReadOnlyList<string> filePaths)
    {
        var dataSources = filePaths.SelectMany(this.DataSourcesOf).Distinct().ToList();
        return DataSourceRequirements.Of(dataSources, [..dataSources.Select(_ => 1)], this.organizationMinimum);
    }

    /// <summary>
    /// The local data sources which hold a file.
    /// </summary>
    /// <param name="filePath">The full path of the file.</param>
    /// <returns>The data sources; empty when the file lies in none.</returns>
    public IReadOnlyList<IDataSource> DataSourcesOf(string filePath)
    {
        if (this.places.Count == 0 || !TryGetFullPath(filePath, out var fullPath))
            return [];

        var resolvedPath = Compose(PathTools.ResolveLinks(fullPath));
        return [..this.places.Where(place => Holds(place, fullPath, resolvedPath)).Select(place => place.DataSource)];
    }

    private static bool Holds(LocalDataSourcePlace place, string fullPath, string resolvedPath) => place.IsFolder
        ? PathTools.IsInsideDirectory(place.FullPath, fullPath) || PathTools.IsInsideDirectory(place.ResolvedPath, resolvedPath)
        : string.Equals(place.FullPath, fullPath, PathTools.COMPARISON) || string.Equals(place.ResolvedPath, resolvedPath, PathTools.COMPARISON);

    private static bool TryGetFullPath(string path, out string fullPath)
    {
        try
        {
            fullPath = Compose(Path.GetFullPath(path));
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            fullPath = string.Empty;
            return false;
        }
    }

    private static string Compose(string path) => path.IsNormalized(NormalizationForm.FormC) ? path : path.Normalize(NormalizationForm.FormC);
}