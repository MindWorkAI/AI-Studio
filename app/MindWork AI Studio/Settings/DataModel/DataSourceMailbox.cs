using System.Text.Json.Serialization;

using AIStudio.Provider;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;

namespace AIStudio.Settings.DataModel;

/// <summary>
/// An e-mail mailbox on an IMAP server, which AI Studio embeds and indexes itself.
/// </summary>
/// <remarks>
/// Mailboxes are kept in Data.Mailboxes rather than in DataSources, which is why this is no
/// IDataSource: classic RAG, Semantic Search and the AI operations never see a mailbox. Only the mail
/// tools read from one.
/// </remarks>
public record struct DataSourceMailbox: IIndexedDataSource, ISecretId
{
    public DataSourceMailbox()
    {
    }

    /// <inheritdoc />
    public uint Num { get; set; }

    /// <inheritdoc />
    public string Id { get; set; } = Guid.Empty.ToString();

    /// <inheritdoc />
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc />
    public DataSourceType Type { get; set; } = DataSourceType.MAILBOX;

    /// <inheritdoc />
    public bool IsEnterpriseConfiguration { get; set; }

    /// <inheritdoc />
    public Guid EnterpriseConfigurationPluginId { get; set; } = Guid.Empty;

    /// <inheritdoc />
    public string EmbeddingId { get; set; } = Guid.Empty.ToString();

    /// <inheritdoc />
    public int MaxChunkTokenLength { get; set; }

    /// <inheritdoc />
    public int ChunkOverlapTokenLength { get; set; } = DataSourceEmbeddingService.DEFAULT_CHUNK_OVERLAP_TOKEN_LENGTH;

    /// <inheritdoc />
    /// <remarks>
    /// The dialog suggests a level for a new mailbox, see DataSourceMailboxDialog.NEW_MAILBOX_CONFIDENCE_LEVEL,
    /// and the user may choose any other one which IsAllowedMailboxConfidence accepts. The default here is NONE
    /// on purpose: when the settings hold no level, or one nobody can read, no provider may read the mailbox.
    /// </remarks>
    [JsonConverter(typeof(MailboxConfidenceLevelConverter))]
    public ConfidenceLevel ConfidenceLevel { get; set; } = ConfidenceLevel.NONE;

    /// <inheritdoc />
    public DateTimeOffset? UpdatesPausedSinceUtc { get; set; }

    /// <summary>
    /// The host name of the IMAP server, e.g., imap.example.org.
    /// </summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// The port of the IMAP server. The default is the one for IMAP with TLS from the first byte on.
    /// </summary>
    public int Port { get; set; } = MailboxTransportSecurityExtensions.SSL_ON_CONNECT_PORT;

    /// <summary>
    /// How the connection to the IMAP server is encrypted.
    /// </summary>
    public MailboxTransportSecurity TransportSecurity { get; set; } = MailboxTransportSecurity.SSL_ON_CONNECT;

    /// <summary>
    /// How AI Studio signs in to the IMAP server.
    /// </summary>
    public MailboxAuthMethod AuthMethod { get; set; } = MailboxAuthMethod.PASSWORD;

    /// <summary>
    /// The encoding in which the username and the password are sent when signing in, stored by its
    /// name, e.g., "utf-8" or "windows-1252".
    /// </summary>
    /// <remarks>
    /// A mailbox stored before this setting existed loads with UTF-8, which AI Studio always used
    /// until then. A name this version does not know, e.g., one written into the settings by hand, keeps
    /// the mailbox from signing in at all, cf. MailboxPasswordEncoding.IsKnown.
    /// </remarks>
    public MailboxPasswordEncoding PasswordEncoding { get; set; } = MailboxPasswordEncoding.DEFAULT;

    /// <summary>
    /// The username to sign in with, often the e-mail address.
    /// </summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// The folder to which the synchronization and all mail tools are restricted, together with its subfolders.
    /// </summary>
    /// <remarks>
    /// The full path as the server names it, including the server's own hierarchy delimiter. Empty
    /// means the whole mailbox, apart from the trash and the junk folder. The sent mails and the
    /// drafts may come along from outside of it, see IncludeSentAndDrafts.
    /// </remarks>
    public string RootFolder { get; set; } = string.Empty;

    /// <summary>
    /// Whether the folders for sent mails and for drafts are synchronized as well, when they lie outside the root folder.
    /// </summary>
    /// <remarks>
    /// Without a root folder, both belong to the whole mailbox anyway. Only the folders the server
    /// marks as such count, without their subfolders. A mailbox stored before this setting existed
    /// loads with it switched on, so that its next sync fetches them.
    /// </remarks>
    public bool IncludeSentAndDrafts { get; set; } = true;

    /// <summary>
    /// The folder into which AI Studio moves the mails the AI deletes.
    /// </summary>
    /// <remarks>
    /// The full path as the server names it, which may lie outside the root folder. Empty, as in a
    /// mailbox stored before this setting existed, stands for the folder AI Studio creates by itself, see
    /// MailDeletionFolder. No mailbox of the same account indexes either of them.
    /// </remarks>
    public string DeletionFolder { get; set; } = string.Empty;

    /// <summary>
    /// How far back the index reaches. Flagged mails and drafts are indexed regardless of their age.
    /// </summary>
    public MailboxMaxAge MaxAge { get; set; } = MailboxMaxAge.LAST_12_MONTHS;

    /// <summary>
    /// Whether the text of attached documents is indexed as well.
    /// </summary>
    public bool IndexAttachments { get; set; } = true;

    /// <summary>
    /// The size in megabytes up to which the text of an attachment is indexed. Of a larger one, only the name is.
    /// </summary>
    public int MaxAttachmentSizeMegabytes { get; set; } = 10;

    /// <summary>
    /// Where a chat may still send data, once it has read from this mailbox.
    /// </summary>
    /// <remarks>
    /// An organization may demand a stricter one, see DataMailboxes.MinimumOutboundDataRestriction.
    /// </remarks>
    public OutboundDataRestriction OutboundDataRestriction { get; set; } = OutboundDataRestriction.ONLY_CONFIGURED_SERVICES;

    /// <summary>
    /// The maximum number of mails one search returns. Searched page by page, it is the size of a page.
    /// </summary>
    public ushort MaxMatches { get; set; } = 10;

    #region Implementation of ISecretId

    /// <remarks>
    /// The OS keyring stores the password under this ID together with the name of the mailbox, so
    /// that the user recognizes the entry there. Renaming a mailbox therefore stores the password
    /// anew, and deletes the old entry.
    /// </remarks>
    [JsonIgnore]
    string ISecretId.SecretId => this.IsEnterpriseConfiguration ? $"{ISecretId.ENTERPRISE_KEY_PREFIX}::{this.Id}" : this.Id;

    [JsonIgnore]
    string ISecretId.SecretName => this.Name;

    #endregion
}