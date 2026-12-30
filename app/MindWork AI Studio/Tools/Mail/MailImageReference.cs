namespace AIStudio.Tools.Mail;

/// <summary>
/// An image which the HTML of a mail shows, and which AI Studio leaves out until the user asks for it.
/// </summary>
/// <param name="Kind">Where the image comes from.</param>
/// <param name="Source">The address of the image as it stands in the HTML, with its entities resolved.</param>
public sealed record MailImageReference(MailImageKind Kind, string Source);