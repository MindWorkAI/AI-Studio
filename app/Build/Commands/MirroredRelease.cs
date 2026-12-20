using System.Text.Json.Nodes;

namespace Build.Commands;

/// <summary>
/// A release whose files are complete and checked, ready for the mirrors.
/// </summary>
/// <param name="Version">The version of the release.</param>
/// <param name="Directory">The folder which holds the files of the release.</param>
/// <param name="Files">All files of the release, sorted by name, without its latest.json.</param>
/// <param name="Manifest">The latest.json of the release, as it came. Each mirror gets a copy with its own download addresses.</param>
/// <param name="IsDownloaded">True, when the command downloaded the files from GitHub into a folder of its own; false, when they come from a folder of the user.</param>
public sealed record MirroredRelease(AppVersion Version, string Directory, IReadOnlyList<ReleaseFile> Files, JsonObject Manifest, bool IsDownloaded)
{
    /// <summary>
    /// The size of all files together, in bytes.
    /// </summary>
    public long TotalSize => this.Files.Sum(file => file.Size);
}