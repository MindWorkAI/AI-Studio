using AIStudio.Tools.OpenXml;

namespace AIStudio.Tests.Tools.OpenXml;

/// <summary>
/// The folder in which StagedDocument puts its files. Tests have no data directory, so it lies in the temporary folder.
/// </summary>
internal static class StagingFolder
{
    /// <summary>
    /// The files in the staging folder; other tests may have left some there.
    /// </summary>
    public static HashSet<string> Files()
    {
        var directory = Path.Join(Path.GetTempPath(), StagedDocument.DIRECTORY);
        return Directory.Exists(directory) ? Directory.EnumerateFiles(directory).ToHashSet() : [];
    }
}