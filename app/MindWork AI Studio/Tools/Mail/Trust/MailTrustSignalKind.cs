namespace AIStudio.Tools.Mail.Trust;

/// <summary>
/// What AI Studio can notice about a mail by itself, without a model.
/// </summary>
/// <remarks>
/// What each kind means for the two texts of a signal stands next to it, see MailTrustSignal.
/// </remarks>
public enum MailTrustSignalKind
{
    /// <summary>
    /// The domain of the sender or of the reply address looks like one the user knows. The subject is the domain, the reference the known one.
    /// </summary>
    DOMAIN_LOOKS_LIKE_KNOWN_ONE,

    /// <summary>
    /// The domain of the sender or of the reply address mixes scripts so that it reads like plain Latin. The subject is the domain.
    /// </summary>
    DOMAIN_MIXES_SCRIPTS,

    /// <summary>
    /// The user knows the name of the sender, but with another address. The subject is the address, the reference the known one.
    /// </summary>
    KNOWN_NAME_WITH_OTHER_ADDRESS,

    /// <summary>
    /// The name of the sender contains a mail address which is not theirs. The subject is the address in the name, the reference the real one.
    /// </summary>
    NAME_CONTAINS_OTHER_ADDRESS,

    /// <summary>
    /// An answer would go to another domain than that of the sender. The subject is the address for answers, the reference that of the sender.
    /// </summary>
    REPLY_GOES_TO_OTHER_DOMAIN,

    /// <summary>
    /// The mail names several senders. The subject is how many.
    /// </summary>
    SEVERAL_SENDERS,

    /// <summary>
    /// The text of a link names another server than the one it leads to. The subject is the server, the reference the one the text names.
    /// </summary>
    LINK_NAMES_OTHER_SERVER,

    /// <summary>
    /// A link leads to a server which has no name but only a number. The subject is that number.
    /// </summary>
    LINK_TO_IP_ADDRESS,

    /// <summary>
    /// A link leads to a domain which looks like one the user knows, or which mixes scripts so that it reads like plain Latin.
    /// The subject is the domain, the reference the known one, or empty.
    /// </summary>
    LINK_TO_IMITATED_DOMAIN,

    /// <summary>
    /// An attachment can run code or open a form, as fraudsters use them. The subject is the name of the file.
    /// </summary>
    RISKY_ATTACHMENT,

    /// <summary>
    /// The domain of the sender or of the reply address differs from a known one in a single place. The subject is the domain, the reference the known one.
    /// </summary>
    DOMAIN_IS_SIMILAR_TO_KNOWN_ONE,

    /// <summary>
    /// A domain has letters beyond the basic Latin ones. The subject is the domain.
    /// </summary>
    DOMAIN_HAS_FOREIGN_LETTERS,

    /// <summary>
    /// The mail was handed in under another domain than that of the sender, as mass mailings are. The subject is that domain.
    /// </summary>
    OTHER_RETURN_PATH,
}