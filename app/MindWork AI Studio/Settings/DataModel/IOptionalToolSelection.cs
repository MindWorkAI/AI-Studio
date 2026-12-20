namespace AIStudio.Settings.DataModel;

/// <summary>
/// The settings of an assistant whose tool selection the user may show or hide.
/// </summary>
public interface IOptionalToolSelection : IToolPreselection
{
    /// <summary>
    /// Show the tool selection in this assistant?
    /// </summary>
    /// <remarks>
    /// A hidden selection means no tools at all, whatever PreselectedToolIds holds. Each assistant chooses its
    /// default: it shows the selection where tools may help with the task, so that users learn they can pick
    /// some, and hides it where it only works on a given text, so that tools would add time and cost without a
    /// gain.
    /// </remarks>
    public bool ShowToolSelection { get; set; }
}