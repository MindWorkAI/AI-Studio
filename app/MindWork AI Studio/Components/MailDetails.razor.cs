using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

/// <summary>
/// Shows what the header of a mail says, and which attachments it has.
/// </summary>
/// <remarks>
/// The attachments have only a name and a size here: AI Studio opens none of them.
/// </remarks>
public partial class MailDetails : MSGComponentBase
{
    private static readonly MailAddressRole[] ROLES =
    [
        MailAddressRole.FROM,
        MailAddressRole.SENDER,
        MailAddressRole.REPLY_TO,
        MailAddressRole.TO,
        MailAddressRole.CC,
        MailAddressRole.BCC,
    ];

    /// <summary>
    /// The mail.
    /// </summary>
    [Parameter]
    public MailView Mail { get; set; } = null!;

    private string GetRoleName(MailAddressRole role) => role switch
    {
        MailAddressRole.FROM => T("From"),
        MailAddressRole.SENDER => T("Sent by"),
        MailAddressRole.REPLY_TO => T("Replies go to"),
        MailAddressRole.TO => T("To"),
        MailAddressRole.CC => T("Cc"),
        MailAddressRole.BCC => T("Bcc"),

        _ => string.Empty,
    };

    /// <summary>
    /// Lists the addresses of a role.
    /// </summary>
    /// <remarks>
    /// Many mails name their author as the sender and for the replies once more. Only another address is worth a line.
    /// </remarks>
    private string GetAddresses(MailAddressRole role)
    {
        var addresses = this.AddressesOf(role);
        if (role is MailAddressRole.SENDER or MailAddressRole.REPLY_TO && addresses.All(address => this.AddressesOf(MailAddressRole.FROM).Any(author => IsSameAddress(address, author))))
            return string.Empty;

        return string.Join(", ", addresses.Select(DescribeAddress));
    }

    private List<MailAddressRecord> AddressesOf(MailAddressRole role) => this.Mail.Addresses.Where(address => address.Role == role).ToList();

    private static bool IsSameAddress(MailAddressRecord first, MailAddressRecord second) => first.Address.Equals(second.Address, StringComparison.OrdinalIgnoreCase);

    private static string DescribeAddress(MailAddressRecord address) => address.DisplayName.Length > 0 ? $"{address.DisplayName} <{address.Address}>" : address.Address;

    private static string DescribeDate(DateTimeOffset date) => date.ToLocalTime().ToString("f", I18N.I.Culture);

    private string DescribeAttachment(MailViewAttachment attachment) => $"{(attachment.Name.Length > 0 ? attachment.Name : T("Attachment without a name"))} ({attachment.SizeBytes.FileSize()})";
}