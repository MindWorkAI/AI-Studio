using AIStudio.Tools.FileWriting;
using AIStudio.Tools.Services;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows below an answer which files the AI wrote onto the computer of the user while it answered.
/// </summary>
/// <remarks>
/// A list of its own rather than a group of the sources: the answer does not rest on these files, and an export of the
/// answer leaves them out. A former version of AI Studio could also not load a chat whose sources name an origin it does
/// not know.
/// </remarks>
public partial class WrittenFilesList : MSGComponentBase
{
    /// <summary>
    /// The files to show, each of them once, see WrittenFileExtensions.
    /// </summary>
    [Parameter]
    public IReadOnlyList<WrittenFile> Files { get; set; } = [];

    [Inject]
    private RustService RustService { get; init; } = null!;

    /// <summary>
    /// The files which are no longer at their place, by their paths, as FileActions found out.
    /// </summary>
    private readonly HashSet<string> missingFiles = new(PathTools.COMPARER);

    /// <summary>
    /// Whether the path is a link which opens the file.
    /// </summary>
    /// <remarks>
    /// Not when the file is gone, where a link would only fail, and not when the system would run the file instead of
    /// showing it: a click on what an AI wrote never starts anything. The user still finds such a file in the file manager.
    /// </remarks>
    private bool CanBeOpened(WrittenFile file) => !this.missingFiles.Contains(file.Path) && !LaunchableFiles.IsLaunchable(file.Path);

    private async Task Open(WrittenFile file) => await new SourceDocumentLocation(file.Path, null).OpenAsync(this.RustService);

    private void NoteExistence(WrittenFile file, bool exists)
    {
        if (exists)
            this.missingFiles.Remove(file.Path);
        else
            this.missingFiles.Add(file.Path);
    }
}