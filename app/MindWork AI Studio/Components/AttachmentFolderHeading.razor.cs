using AIStudio.Settings;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// The heading above the attached files of one folder, in the list of attached files.
/// </summary>
/// <remarks>
/// A folder of the user shows its path, which the user knows. A folder which AI Studio keeps in its data directory
/// shows a name instead, see AppFileLocation: its path means nothing to the user. The path of each file stays at hand
/// all the same, in the copy button of its preview, see FileDialogTitle.
/// </remarks>
public partial class AttachmentFolderHeading : MSGComponentBase
{
    /// <summary>
    /// The path of a file in the folder.
    /// </summary>
    [Parameter]
    public string FilePath { get; set; } = string.Empty;

    private string Name => AppFileLocation.Of(this.FilePath, SettingsManager.DataDirectory).Label ?? Path.GetDirectoryName(this.FilePath) ?? string.Empty;
}