namespace AIStudio.Tools.FileWriting;

/// <summary>
/// Why the write folder of the settings cannot be written into, see FileWriteRoots.Resolve.
/// </summary>
internal enum WriteFolderIssue
{
    /// <summary>
    /// The write folder can be used, or it will be created by the first file.
    /// </summary>
    NONE,

    /// <summary>
    /// The settings name no write folder, and AI Studio has none to suggest, e.g., in a Flatpak without the right to write there.
    /// </summary>
    NOT_SET,

    /// <summary>
    /// The entry of the settings names no folder on this computer, e.g., C:\Data on a Mac.
    /// </summary>
    NOT_ON_THIS_COMPUTER,

    /// <summary>
    /// Neither the folder nor the folder it lies in exists right now, e.g., because a drive is not connected.
    /// </summary>
    MISSING,

    /// <summary>
    /// The exclusion list leaves the folder out.
    /// </summary>
    EXCLUDED,
}