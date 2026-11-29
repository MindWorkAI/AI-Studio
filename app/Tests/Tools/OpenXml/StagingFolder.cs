namespace AIStudio.Tests.Tools.OpenXml;

/// <summary>
/// The folder in which StagedDocument puts its files: the temporary folder of AI Studio, which lies below the data
/// directory of the tests, see TestHost.
/// </summary>
internal static class StagingFolder
{
    /// <summary>
    /// The files in the staging folder; other tests may have left some there.
    /// </summary>
    public static HashSet<string> Files()
    {
        var directory = Path.Join(TestHost.DATA_DIRECTORY, "tmp");
        return Directory.Exists(directory) ? Directory.EnumerateFiles(directory).ToHashSet() : [];
    }
}