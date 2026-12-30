namespace AIStudio.Components;

/// <summary>
/// What the text of a path given to FileActions names. What lies at a PATH on this computer is another question, see PathTarget.
/// </summary>
internal enum FileActionsKind
{
    /// <summary>
    /// Nothing the user could go to from here, such as a relative path.
    /// </summary>
    NONE,

    /// <summary>
    /// The absolute path of a file or a folder.
    /// </summary>
    PATH,

    /// <summary>
    /// The address of a web page.
    /// </summary>
    WEB_PAGE,

    /// <summary>
    /// The address of a mail in one of the mailboxes of the user, see SourceExtensions.CreateMailSourceUrl.
    /// </summary>
    MAIL,
}