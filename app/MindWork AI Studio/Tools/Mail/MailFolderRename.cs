namespace AIStudio.Tools.Mail;

/// <summary>
/// That a folder got another name, and what it means for every path which AI Studio keeps.
/// </summary>
/// <remarks>
/// A server renames the folders inside it along, so their paths change as well. None of them gets
/// into another folder by that.
/// </remarks>
/// <param name="OldPath">The full path the folder had.</param>
/// <param name="NewPath">The full path it has now.</param>
/// <param name="DirectorySeparator">The hierarchy delimiter of the server, or the null character when it has none.</param>
public sealed record MailFolderRename(string OldPath, string NewPath, char DirectorySeparator)
{
    /// <summary>
    /// Whether a path named the folder, or one inside it.
    /// </summary>
    /// <param name="folderPath">The full path of a folder.</param>
    public bool Affects(string folderPath) => folderPath == this.OldPath || (this.DirectorySeparator is not '\0' && folderPath.StartsWith(this.OldPath + this.DirectorySeparator, StringComparison.Ordinal));

    /// <summary>
    /// Tells the path a folder has now.
    /// </summary>
    /// <param name="folderPath">The full path it had.</param>
    /// <returns>The path, which stays the same for a folder the renaming does not affect.</returns>
    public string GetNewPath(string folderPath) => this.Affects(folderPath) ? this.NewPath + folderPath[this.OldPath.Length..] : folderPath;
}