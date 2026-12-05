using Microsoft.Extensions.FileProviders;

namespace AIStudio.TrimSmokeTest;

/// <summary>
/// Walks through the files which AI Studio embeds, as its manifest lists them.
/// </summary>
/// <remarks>
/// The manifest lists every file of an EmbeddedResource item. The build, however, takes a file whose name ends like a
/// culture, e.g., "values.de.json", for a resource of that culture and moves it into a satellite assembly. The manifest
/// then names a resource which the app does not carry, so a release cannot read the file, while a development build
/// reads it from the disk. The tests of the app compile this file, too, see Tests.csproj, so that both check the same
/// way.
/// </remarks>
public static class EmbeddedFileWalker
{
    /// <summary>
    /// Lists every file below a folder of the embedded files.
    /// </summary>
    /// <param name="files">The embedded files.</param>
    /// <param name="folder">The folder, relative to the root of the files; empty for the root itself.</param>
    /// <returns>The paths of the files, relative to the root of the files.</returns>
    public static IEnumerable<string> FindAll(IFileProvider files, string folder = "")
    {
        // The embedded files know their root as "/" only; an empty path finds nothing:
        foreach (var entry in files.GetDirectoryContents(folder.Length is 0 ? "/" : folder))
        {
            var path = folder.Length is 0 ? entry.Name : $"{folder}/{entry.Name}";
            if (!entry.IsDirectory)
            {
                yield return path;
                continue;
            }

            foreach (var file in FindAll(files, path))
                yield return file;
        }
    }

    /// <summary>
    /// Lists the files which the manifest names, but which the app cannot open.
    /// </summary>
    /// <param name="files">The embedded files.</param>
    /// <returns>The paths of these files, relative to the root of the files; empty when the app can open every file.</returns>
    public static IReadOnlyList<string> FindUnreadable(IFileProvider files) => [.. FindAll(files).Where(path => !CanOpen(files, path))];

    /// <summary>
    /// Checks whether the app can open an embedded file.
    /// </summary>
    /// <param name="files">The embedded files.</param>
    /// <param name="path">The path of the file, relative to the root of the files.</param>
    private static bool CanOpen(IFileProvider files, string path)
    {
        try
        {
            using var stream = files.GetFileInfo(path).CreateReadStream();
            return true;
        }
        catch (InvalidOperationException)
        {
            // The manifest names a resource which the assembly does not carry:
            return false;
        }
    }
}