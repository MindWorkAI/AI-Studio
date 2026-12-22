using AIStudio.Settings;

namespace AIStudio.Tools.FileSearch;

/// <summary>
/// Where a local data source lies, as LocalFileRequirements compares it with the files of the Files tools.
/// </summary>
/// <param name="DataSource">The data source, a folder or a single file.</param>
/// <param name="IsFolder">Whether the data source is a folder, which counts for every file below it, or a single file.</param>
/// <param name="FullPath">Its path, made full and composed (NFC).</param>
/// <param name="ResolvedPath">The same path with every link along it resolved, see PathTools.ResolveLinks, composed as well.</param>
internal sealed record LocalDataSourcePlace(IDataSource DataSource, bool IsFolder, string FullPath, string ResolvedPath);