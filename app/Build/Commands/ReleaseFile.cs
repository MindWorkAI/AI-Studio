namespace Build.Commands;

/// <summary>
/// One file of a release, as the mirrors receive it.
/// </summary>
/// <param name="Name">The name of the file, as on the release page on GitHub, e.g., MindWork.AI.Studio_x64-setup.nsis.zip.</param>
/// <param name="Path">Where the file lies on this computer.</param>
/// <param name="Size">The size of the file in bytes.</param>
/// <param name="Sha256">The SHA-256 hash of the file, in lowercase hexadecimal digits.</param>
public sealed record ReleaseFile(string Name, string Path, long Size, string Sha256);