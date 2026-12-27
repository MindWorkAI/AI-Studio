using AIStudio.Tools.Rust;

namespace AIStudio.Tools.FileWriting;

/// <summary>
/// The folder into which the AI writes files in every chat while the settings name none.
/// </summary>
/// <remarks>
/// AI Studio finds it once, see WriteFolder.FindDefault, and keeps it until it stops: neither the documents folder nor
/// the permissions of a Flatpak change before the next start.
/// </remarks>
/// <param name="FullPath">The full path of the folder, which need not exist yet; null when there is none.</param>
/// <param name="LinuxPackageType">How AI Studio was packaged, for telling why there is no such folder or why AI Studio cannot write somewhere.</param>
public sealed record DefaultWriteFolder(string? FullPath, LinuxPackageType LinuxPackageType);