using System.Net.Sockets;
using System.Text;

using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases.IndexStore;

using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;

using MimeKit;

namespace AIStudio.Tools.Mail;

/// <summary>
/// A connection to the IMAP server of a mailbox: connects, signs in, and works with the folders.
/// </summary>
/// <remarks>
/// Every sign-in is exactly one attempt with the password. An IMAP client would otherwise try one
/// mechanism after the other and the LOGIN command last, and a directory such as Active Directory
/// counts each rejected attempt on its way to locking the account. For the same reason, nothing is
/// sent at all when the password is empty, a setting is unknown to this version, or the encoding of
/// the mailbox cannot carry the username and the password, cf. TryPrepareSignIn. AI Studio never
/// switches to another encoding on its own: only the user chooses another one.<br/><br/>
/// Before signing in, the caller has to make sure that no failed sign-in is on record for this
/// mailbox. Whatever fails arrives as MailboxConnectionException with its failure code. The answers of
/// a server may name the user, so none of them goes into the log: the caller logs the mailbox ID and
/// the failure code instead. The one exception is what the server says it can do, cf.
/// MailServerCapabilitiesLog.
/// </remarks>
public sealed partial class ImapMailboxConnector : IAsyncDisposable
{
    /// <summary>
    /// The longest folder name accepted when creating a folder.
    /// </summary>
    public const int MAX_FOLDER_NAME_LENGTH = 200;

    /// <summary>
    /// The largest text part which is fetched, in bytes. Nobody writes a mail that long; a part this
    /// large is a generated report or a newsletter gone wrong, and its mail is indexed by its header
    /// block alone.
    /// </summary>
    public const long MAX_TEXT_PART_BYTES = 4 * 1024 * 1024;

    /// <summary>
    /// The longest single header field which is read, in bytes. MimeKit reads 32 KB by default, and the
    /// IMAP client hands over a mail with a longer one with an empty header block. A mail to several
    /// hundred people has such a To field, and so has a long thread its References field.
    /// </summary>
    internal const int MAX_HEADER_FIELD_BYTES = 1024 * 1024;

    /// <summary>
    /// How many UIDs go into one FETCH. A long list of scattered UIDs makes a long command line, and
    /// some servers refuse lines beyond a few kilobytes.
    /// </summary>
    private const int MAX_UIDS_PER_FETCH = 500;

    /// <summary>
    /// The longest time to wait for changes at a stretch, cf. WaitForChangesAsync.
    /// </summary>
    /// <remarks>
    /// Gmail no longer notices the end of a wait which took five minutes, and the connection hangs
    /// from then on, cf. https://github.com/jstedfast/MailKit/issues/1697. Many routers and firewalls
    /// drop a connection which is silent for much longer, too.
    /// </remarks>
    public static readonly TimeSpan LONGEST_WAIT = TimeSpan.FromMinutes(4);

    private const string PLAIN_MECHANISM = "PLAIN";

    /// <summary>
    /// What a server is asked to tell a MailFolderState. The IMAP client leaves out HIGHESTMODSEQ for
    /// a server without CONDSTORE, which would answer it with an error.
    /// </summary>
    private const StatusItems FOLDER_STATE_ITEMS = StatusItems.UidValidity | StatusItems.UidNext | StatusItems.HighestModSeq | StatusItems.Count | StatusItems.Unread;

    /// <summary>
    /// The IMAP section of the text of a mail, i.e., everything below its header.
    /// </summary>
    private const string TEXT_SECTION = "TEXT";

    /// <summary>
    /// Characters IMAP reserves as wildcards in LIST, which therefore make no folder name.
    /// </summary>
    private static readonly char[] LIST_WILDCARDS = ['*', '%'];

    /// <summary>
    /// How long a single command may take until the connection counts as lost.
    /// </summary>
    private static readonly TimeSpan COMMAND_TIMEOUT = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long saying goodbye to the server may take. The connection is closed either way.
    /// </summary>
    private static readonly TimeSpan DISCONNECT_TIMEOUT = TimeSpan.FromSeconds(5);

    static ImapMailboxConnector()
    {
        //
        // The IMAP client reads every header block with the default options of MimeKit and takes no
        // options of its own. Raised here, the limit holds before the first mail is fetched:
        //
        ParserOptions.Default.MaxHeaderLength = Math.Max(ParserOptions.Default.MaxHeaderLength, MAX_HEADER_FIELD_BYTES);
    }

    private readonly MailServerCapabilitiesLog capabilitiesLog;

    private readonly ImapClient client;

    /// <summary>
    /// The folder the reading methods work in, cf. OpenFolderAsync.
    /// </summary>
    private IMailFolder? openFolder;

    /// <summary>
    /// Whether the server refused to list the folders together with their states, although it offers that.
    /// </summary>
    private bool refusesFolderStates;

    /// <param name="capabilitiesLog">Gets to know what the server can do. Whoever connects again and again keeps one of them, since it knows what the log says already.</param>
    internal ImapMailboxConnector(MailServerCapabilitiesLog capabilitiesLog) : this(capabilitiesLog, new ImapClient
    {
        Timeout = (int)COMMAND_TIMEOUT.TotalMilliseconds,

        //
        // Revocation lists are not checked, as with the HTTP connections of AI Studio. Otherwise a
        // server with an internal CA would fail as soon as the list of that CA is out of reach,
        // which is common inside a Flatpak and outside the company network.
        //
        CheckCertificateRevocation = false,
    })
    {
    }

    /// <summary>
    /// Works with a client which a test connected to a server of its own.
    /// </summary>
    /// <remarks>
    /// Only for tests: the app always connects by itself, and never without encryption, cf.
    /// TryGetSocketOptions.
    /// </remarks>
    /// <param name="capabilitiesLog">Gets to know what the server can do.</param>
    /// <param name="client">The client, connected but not signed in.</param>
    internal ImapMailboxConnector(MailServerCapabilitiesLog capabilitiesLog, ImapClient client)
    {
        this.capabilitiesLog = capabilitiesLog;
        this.client = client;
    }

    /// <summary>
    /// Whether the server tells which mails changed since a point it handed out before (CONDSTORE).
    /// Without it, the flags of every mail have to be fetched to find the changed ones.
    /// </summary>
    public bool SupportsChangeTracking => this.client.Capabilities.Contains(ImapCapability.CondStore);

    /// <summary>
    /// Whether the server announces changes of the open folder on its own (IDLE). Without it, WaitForChangesAsync asks every minute.
    /// </summary>
    public bool SupportsAnnouncements => this.client.Capabilities.Contains(ImapCapability.Idle);

    /// <summary>
    /// Whether the server tells within a single answer how all folders stand (LIST-STATUS), cf. GetFoldersAsync.
    /// </summary>
    public bool ListsFolderStates => !this.refusesFolderStates && this.client.Capabilities.Contains(ImapCapability.ListStatus);

    /// <summary>
    /// When the sign-in succeeded, or null before.
    /// </summary>
    public DateTimeOffset? SignedInAtUtc { get; private set; }

    /// <summary>
    /// How long the server may take to answer when nothing but a sign of life is expected of it.
    /// </summary>
    /// <remarks>
    /// Far less than COMMAND_TIMEOUT, since the answer takes the server no work at all. Only a test
    /// sets another value.
    /// </remarks>
    internal TimeSpan AnswerLimit { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Connects to the IMAP server of the mailbox and signs in.
    /// </summary>
    /// <param name="mailbox">The mailbox to connect to.</param>
    /// <param name="password">The password, as stored in the OS keyring or just typed in.</param>
    /// <param name="policy">Which mail servers the organization allows, and which encodings it names for them. Every connection passes here, so this is where a server it does not allow is refused, and where its encoding takes effect.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="MailboxConnectionException">The connection or the sign-in failed.</exception>
    public async Task ConnectAsync(DataSourceMailbox mailbox, string password, MailServerPolicy policy, CancellationToken token)
    {
        if (!TryGetSocketOptions(mailbox.TransportSecurity, out var socketOptions) || mailbox.AuthMethod is not MailboxAuthMethod.PASSWORD || policy.GetPasswordEncoding(mailbox) is not { TextEncoding: { } textEncoding } passwordEncoding || !MailServerHosts.TryGetIdnHost(mailbox.Host, out var idnHost) || mailbox.Port is < 1 or > 65535 || string.IsNullOrWhiteSpace(mailbox.Username) || string.IsNullOrEmpty(password))
            throw new MailboxConnectionException(MailboxConnectionFailure.INVALID_SETTINGS, "The mailbox settings are incomplete, or this version of AI Studio does not know them.");

        if (!policy.IsAllowed(mailbox.Host))
            throw new MailboxConnectionException(MailboxConnectionFailure.SERVER_NOT_ALLOWED, "The organization allows only its own mail servers, and the server of this mailbox is none of them.");

        // Only the client of a test is connected already, cf. the internal constructor:
        if (!this.client.IsConnected)
            await this.ConnectToServerAsync(idnHost, mailbox.Port, socketOptions, token);

        var capabilitiesBeforeSignIn = MailServerCapabilities.Read(this.client.Capabilities);
        var isSignedIn = false;
        try
        {
            var offersPlain = this.client.AuthenticationMechanisms.Contains(PLAIN_MECHANISM);
            if (!TryPrepareSignIn(passwordEncoding, mailbox.Username, password, offersPlain, out var preparedUsername, out var preparedPassword))
                throw new MailboxConnectionException(MailboxConnectionFailure.UNSUITABLE_ENCODING, "The encoding of the mailbox cannot carry the username and the password to this IMAP server.");

            await this.SignInAsync(textEncoding, preparedUsername, preparedPassword, offersPlain, token);
            isSignedIn = true;
            this.SignedInAtUtc = DateTimeOffset.UtcNow;
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Signing in to the IMAP server failed: {failure}.", e);
        }
        finally
        {
            this.capabilitiesLog.Write(mailbox.Id, isSignedIn, isSignedIn ? MailServerCapabilities.Read(this.client.Capabilities) : capabilitiesBeforeSignIn);
        }
    }

    /// <summary>
    /// Finds out whether the server still answers, after nobody used the connection for a while.
    /// </summary>
    /// <remarks>
    /// Many a connection is dead without anybody noticing, e.g., after the computer slept or changed
    /// the network. Only a command tells, and without an answer, the connection is of no use anymore.
    /// </remarks>
    /// <param name="token">The cancellation token.</param>
    /// <returns>True when the server answered.</returns>
    public async Task<bool> IsAliveAsync(CancellationToken token)
    {
        using var limitSource = CancellationTokenSource.CreateLinkedTokenSource(token);
        limitSource.CancelAfter(this.AnswerLimit);
        try
        {
            await this.client.NoOpAsync(limitSource.Token);
            return true;
        }
        catch (Exception e) when (Classify(e, token) is not null)
        {
            return false;
        }
    }

    /// <summary>
    /// Lists all folders of the mailbox, ordered by their full names.
    /// </summary>
    /// <remarks>
    /// A server with LIST-STATUS tells within the one answer how every folder stands. For any other
    /// one, the IMAP client would ask about each folder in turn, those included which the caller has
    /// no use for, and fail as a whole at the first folder the server refuses to talk about. So the
    /// states stay unknown then, and the caller asks about the folders it needs, cf.
    /// GetFolderStateAsync.<br/><br/>
    /// The open folder is closed first, since a server need not tell how that one stands.
    /// </remarks>
    /// <param name="withStates">Whether to ask how the folders stand as well.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The folders, each with its state where the server told it.</returns>
    /// <exception cref="MailboxConnectionException">The server could not list the folders.</exception>
    public async Task<IReadOnlyList<MailServerFolder>> GetFoldersAsync(bool withStates, CancellationToken token)
    {
        try
        {
            await this.CloseOpenFolderAsync(token);

            var folders = new Dictionary<string, MailServerFolder>(StringComparer.Ordinal);
            var listsStates = withStates && this.ListsFolderStates;
            foreach (var folderNamespace in this.client.PersonalNamespaces)
            {
                IList<IMailFolder> listedFolders;
                try
                {
                    listedFolders = await this.client.GetFoldersAsync(folderNamespace, listsStates ? FOLDER_STATE_ITEMS : StatusItems.None, false, token);
                }
                catch (ImapCommandException) when (listsStates)
                {
                    // The server offers LIST-STATUS, yet refuses the command. The folders matter more than their states:
                    this.refusesFolderStates = true;
                    listsStates = false;
                    listedFolders = await this.client.GetFoldersAsync(folderNamespace, StatusItems.None, false, token);
                }

                foreach (var folder in listedFolders)
                {
                    //
                    // The client keeps what it once learned about a folder. Only a list which carries
                    // the states makes them the current ones:
                    //
                    if (!folder.Attributes.HasFlag(FolderAttributes.NonExistent))
                        folders.TryAdd(folder.FullName, ToServerFolder(folder) with { State = listsStates ? this.ReadToldState(folder) : null });
                }
            }

            // Servers whose personal namespace starts below the inbox, e.g. "INBOX.", do not list it:
            if (this.client.Inbox is { } inbox)
                folders.TryAdd(inbox.FullName, ToServerFolder(inbox));

            return folders.Values.OrderBy(folder => folder.FullName, StringComparer.Ordinal).ToList();
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Listing the folders failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Asks how a folder stands, without opening it (STATUS).
    /// </summary>
    /// <remarks>
    /// Should it be the open folder, it is closed first, since a server need not answer about that one.
    /// </remarks>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>How the folder stands, or null when the server did not tell its UIDVALIDITY.</returns>
    /// <exception cref="MailboxConnectionException">The server did not answer about the folder.</exception>
    public async Task<MailFolderState?> GetFolderStateAsync(string folderPath, CancellationToken token)
    {
        try
        {
            if (this.openFolder?.FullName == folderPath)
                await this.CloseOpenFolderAsync(token);

            var folder = await this.client.GetFolderAsync(folderPath, token);
            await folder.StatusAsync(FOLDER_STATE_ITEMS, token);
            return this.ReadToldState(folder);
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Asking about a folder failed: {failure}.", e);
        }
    }

    /// <summary>
    /// The full name of the folder in which CreateFolderAsync creates the folders of the top level. Empty, unless the server keeps all folders of a user inside another one, mostly the inbox.
    /// </summary>
    public string TopLevelFolderPath => this.client.GetFolder(this.client.PersonalNamespaces[0]).FullName;

    /// <summary>
    /// Creates a folder for mails, and subscribes to it.
    /// </summary>
    /// <remarks>
    /// Many mail programs show only the folders somebody subscribed to, and a server does not do that
    /// on its own. A server which refuses the subscription created the folder all the same. Should the
    /// connection break in between, the next command notices it.<br/><br/>
    /// Do not rely on a failure when the folder exists already: the IMAP client takes the answer
    /// ALREADYEXISTS for a success. Whoever needs to know looks into the list of the folders first.
    /// </remarks>
    /// <param name="parentFullName">The full name of the folder to create it in, or empty for the top level.</param>
    /// <param name="name">The name of the new folder, cf. IsValidFolderName.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The folder the server created.</returns>
    /// <exception cref="ArgumentException">The name is no valid folder name.</exception>
    /// <exception cref="MailboxConnectionException">The server did not create the folder, e.g., because the user may not do so there.</exception>
    public async Task<MailServerFolder> CreateFolderAsync(string parentFullName, string name, CancellationToken token)
    {
        try
        {
            var parent = string.IsNullOrEmpty(parentFullName)
                ? this.client.GetFolder(this.client.PersonalNamespaces[0])
                : await this.client.GetFolderAsync(parentFullName, token);

            var folderName = name.Trim();
            if (!IsValidFolderName(folderName, parent.DirectorySeparator))
                throw new ArgumentException("The folder name is empty, too long, or contains a character the server reserves.", nameof(name));

            var createdFolder = await parent.CreateAsync(folderName, true, token);
            if (createdFolder is null)
                throw new MailboxConnectionException(MailboxConnectionFailure.SERVER_ERROR, "The IMAP server did not report the folder it created.");

            await SubscribeIfPossibleAsync(createdFolder, token);
            return ToServerFolder(createdFolder);
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Creating the folder failed: {failure}.", e);
        }
    }

    private static async Task SubscribeIfPossibleAsync(IMailFolder folder, CancellationToken token)
    {
        try
        {
            await folder.SubscribeAsync(token);
        }
        catch (Exception e) when (Classify(e, token) is not null)
        {
            // The folder is there, and only some mail programs do not show it, cf. CreateFolderAsync.
        }
    }

    /// <summary>
    /// Gives a folder another name. It stays where it is, and keeps its mails and the folders inside it (RENAME).
    /// </summary>
    /// <remarks>
    /// Never rename the inbox: a server would move all of its mails into the new folder instead and leave
    /// an empty inbox behind. Many servers refuse a name another folder has, yet do not rely on that.
    /// Whether the server renamed the folder after a failure tells the list of the folders, as for
    /// everything else which changes something there.
    /// </remarks>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <param name="newName">The new name, without the path, cf. IsValidFolderName.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="ArgumentException">The name is no valid folder name, or the folder is the inbox.</exception>
    /// <exception cref="MailboxConnectionException">The server did not confirm the new name. The folder may have it all the same.</exception>
    public async Task RenameFolderAsync(string folderPath, string newName, CancellationToken token)
    {
        try
        {
            await this.CloseOpenFolderAsync(token);

            var folder = await this.client.GetFolderAsync(folderPath, token);
            if (ToServerFolder(folder).IsInbox || folder.ParentFolder is not { } parent)
                throw new ArgumentException("The inbox and the top of the hierarchy cannot be renamed.", nameof(folderPath));

            var folderName = newName.Trim();
            if (!IsValidFolderName(folderName, folder.DirectorySeparator))
                throw new ArgumentException("The folder name is empty, too long, or contains a character the server reserves.", nameof(newName));

            await folder.RenameAsync(parent, folderName, token);
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Renaming a folder failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Lets the subscriptions follow a folder which got another name.
    /// </summary>
    /// <remarks>
    /// A server keeps them by name, apart from the folders, and most servers leave them alone when a folder
    /// gets another name. Mail programs which show only subscribed folders would then show it no longer, or
    /// under its old name without any mail. Nobody is subscribed to a folder the user does not want to see,
    /// so only the subscriptions which exist follow.<br/><br/>
    /// A server which refuses this renamed the folder all the same. Should the connection break, the next
    /// command notices it.
    /// </remarks>
    /// <param name="rename">The folder, which has its new name already.</param>
    /// <param name="token">The cancellation token.</param>
    public async Task RenameSubscriptionsAsync(MailFolderRename rename, CancellationToken token)
    {
        try
        {
            foreach (var folderNamespace in this.client.PersonalNamespaces)
            {
                var subscribedFolders = await this.client.GetFoldersAsync(folderNamespace, StatusItems.None, true, token);
                foreach (var subscribedFolder in subscribedFolders.Where(folder => rename.Affects(folder.FullName)).ToList())
                {
                    var renamedFolder = await this.client.GetFolderAsync(rename.GetNewPath(subscribedFolder.FullName), token);
                    await renamedFolder.SubscribeAsync(token);
                    await subscribedFolder.UnsubscribeAsync(token);
                }
            }
        }
        catch (Exception e) when (Classify(e, token) is not null)
        {
            // The folder has its new name, and only some mail programs do not show it under that one.
        }
    }

    /// <summary>
    /// Opens a folder for the reading methods below, and reads how it stands.
    /// </summary>
    /// <remarks>
    /// The folder is opened read-only (EXAMINE), so nothing fetched from it can mark a mail as read,
    /// whatever the server makes of the request. Opening a folder does not tell how many of its mails
    /// are unread. That number is the one the server told last, so ask for it beforehand, cf.
    /// GetFoldersAsync and GetFolderStateAsync: a server need not answer STATUS for the open folder.
    /// </remarks>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>How the folder stands.</returns>
    /// <exception cref="MailboxConnectionException">The server could not open the folder.</exception>
    public async Task<MailFolderState> OpenFolderAsync(string folderPath, CancellationToken token)
    {
        try
        {
            var folder = await this.client.GetFolderAsync(folderPath, token);
            await folder.OpenAsync(FolderAccess.ReadOnly, token);
            this.openFolder = folder;

            return this.ReadState(folder);
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Opening a folder failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Waits until something changes in a folder, for a limited time.
    /// </summary>
    /// <remarks>
    /// A server announces changes only in the one folder which is open (IDLE). One which cannot do
    /// that is asked about the folder every minute instead (NOOP).<br/><br/>
    /// An announcement is only a hint. Some servers send it late, others once the wait is over, or not
    /// at all. So ask how the folder stands after every wait, whatever it returned, cf.
    /// GetFolderStateAsync. The folder is closed by then, since a server need not answer about the open
    /// one.<br/><br/>
    /// Nobody announces what changed between two waits. Therefore, the folder is compared with what the
    /// caller knows about it as soon as it is open.<br/><br/>
    /// After an exception, the connection is of no use anymore.
    /// </remarks>
    /// <param name="folderPath">The full path of the folder.</param>
    /// <param name="knownState">How the folder stood when the caller asked last, or null to wait however it stands.</param>
    /// <param name="duration">How long to wait at most, cf. LONGEST_WAIT.</param>
    /// <param name="stopToken">Ends the wait. This is no cancellation: the method returns as usual, and the connection can be used on.</param>
    /// <returns>True when the server announced a change, or the folder no longer stands as the caller knew it. False when the time was up, or the caller ended the wait.</returns>
    /// <exception cref="MailboxConnectionException">The connection broke, or the server did not answer.</exception>
    public async Task<bool> WaitForChangesAsync(string folderPath, MailFolderState? knownState, TimeSpan duration, CancellationToken stopToken)
    {
        try
        {
            // Should it still be open, opening it again would tell nothing new:
            await this.CloseOpenFolderAsync(CancellationToken.None);

            var state = await this.OpenFolderAsync(folderPath, CancellationToken.None);
            var hasChanged = IsAnotherMailCount(state, knownState) || await this.WaitForAnnouncementAsync(duration, stopToken);
            await this.CloseOpenFolderAsync(CancellationToken.None);
            return hasChanged;
        }
        catch (Exception e) when (Classify(e, CancellationToken.None) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Waiting for changes in a folder failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Finds the mails of the open folder which belong into the index.
    /// </summary>
    /// <remarks>
    /// Those which arrived since the given day, and every flagged one, however old. The day counts
    /// as a whole, in the time zone of the server, since that is how IMAP compares dates.
    /// </remarks>
    /// <param name="receivedSince">The first day of the period, or null for all mails.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>Their UIDs, in ascending order.</returns>
    /// <exception cref="MailboxConnectionException">The server could not search the folder.</exception>
    public async Task<IReadOnlyList<long>> SearchIndexedMailsAsync(DateTimeOffset? receivedSince, CancellationToken token)
    {
        var folder = this.GetOpenFolder();
        var query = receivedSince is { } since
            ? SearchQuery.DeliveredAfter(since.UtcDateTime.Date).Or(SearchQuery.Flagged)
            : SearchQuery.All;

        try
        {
            var uids = await folder.SearchAsync(query, token);
            return uids.Select(uid => (long)uid.Id).Order().ToList();
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Searching a folder failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Reads the flags of mails in the open folder.
    /// </summary>
    /// <param name="uids">The UIDs to ask about.</param>
    /// <param name="changedSinceModSeq">With CONDSTORE, only mails changed after this HIGHESTMODSEQ are reported. Null asks about all of them.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The flags by UID. A mail which is gone, or did not change, is missing.</returns>
    /// <exception cref="MailboxConnectionException">The server could not read the flags.</exception>
    public async Task<IReadOnlyDictionary<long, MailFlags>> FetchFlagsAsync(IReadOnlyCollection<long> uids, long? changedSinceModSeq, CancellationToken token)
    {
        var request = new FetchRequest(MessageSummaryItems.UniqueId | MessageSummaryItems.Flags);
        if (changedSinceModSeq is { } modSeq && this.SupportsChangeTracking)
            request.ChangedSince = (ulong)modSeq;

        var flagsByUid = new Dictionary<long, MailFlags>();
        foreach (var summary in await this.FetchAsync(uids, request, token))
            flagsByUid[summary.UniqueId.Id] = MailSummaryReader.ReadFlags(summary.Flags);

        return flagsByUid;
    }

    /// <summary>
    /// Reads what the sync needs to know about mails in the open folder before it fetches any text.
    /// </summary>
    /// <remarks>
    /// That is the complete header block, the structure, the size, the arrival time and the flags,
    /// and the ids by which the server tells a mail apart in every folder, wherever it knows them:
    /// the EMAILID with OBJECTID, the X-GM-MSGID with Gmail. Neither is asked for elsewhere, since a
    /// server answers an item it does not know with an error.
    /// </remarks>
    /// <param name="uids">The UIDs of the mails.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>One summary per mail which still exists.</returns>
    /// <exception cref="MailboxConnectionException">The server could not read the mails.</exception>
    public async Task<IReadOnlyList<IMessageSummary>> FetchSummariesAsync(IReadOnlyCollection<long> uids, CancellationToken token)
    {
        var items = MessageSummaryItems.UniqueId | MessageSummaryItems.Flags | MessageSummaryItems.InternalDate | MessageSummaryItems.Size | MessageSummaryItems.BodyStructure | MessageSummaryItems.Headers;
        if (this.client.Capabilities.Contains(ImapCapability.ObjectID))
            items |= MessageSummaryItems.EmailId;

        if (this.client.Capabilities.Contains(ImapCapability.GMailExt1))
            items |= MessageSummaryItems.GMailMessageId;

        return await this.FetchAsync(uids, new FetchRequest(items), token);
    }

    /// <summary>
    /// Fetches the text parts of a mail in the open folder, and nothing else of it.
    /// </summary>
    /// <remarks>
    /// Attachments stay on the server, cf. FetchAttachmentAsync. A part larger than
    /// MAX_TEXT_PART_BYTES is left out as well.
    /// </remarks>
    /// <param name="summary">The summary of the mail, with its structure.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The HTML and the plain text part, each null when the mail has none.</returns>
    /// <exception cref="MailboxConnectionException">The server could not deliver the parts.</exception>
    public async Task<MailTextParts> FetchTextPartsAsync(IMessageSummary summary, CancellationToken token)
    {
        try
        {
            var htmlBody = await this.FetchTextPartAsync(summary.UniqueId, summary.HtmlBody, token);
            var textBody = await this.FetchTextPartAsync(summary.UniqueId, summary.TextBody, token);
            return new(htmlBody, textBody);
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Fetching the text of a mail failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Fetches one attachment of a mail in the open folder, and writes it out as the file it was.
    /// </summary>
    /// <remarks>
    /// The attachment arrives in pieces, and each is written out as soon as it is there, cf.
    /// MailAttachmentPieces. So even a large attachment takes little memory. Whether it is wanted
    /// at all is checked beforehand, cf. MailAttachmentRules. Only fetching it counts as a failure of
    /// the connection. Decoding or writing it out is a failure of this one attachment, e.g. a full disk.
    /// </remarks>
    /// <param name="uid">The UID of the mail.</param>
    /// <param name="part">The attachment, from the structure of the mail.</param>
    /// <param name="destination">Where the decoded attachment is written to. It is left open.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="MailboxConnectionException">The server could not deliver the attachment.</exception>
    /// <exception cref="InvalidDataException">The attachment cannot be decoded, or the server delivered more than it was asked for.</exception>
    public Task FetchAttachmentAsync(UniqueId uid, BodyPartBasic part, Stream destination, CancellationToken token)
    {
        var folder = this.GetOpenFolder();

        // A mail which consists of this one part has it as its text, cf. RFC 3501, section 6.4.5:
        var section = part.PartSpecifier.Length > 0 ? part.PartSpecifier : TEXT_SECTION;
        return MailAttachmentPieces.WriteDecodedAsync((offset, pieceToken) => FetchAttachmentPieceAsync(folder, uid, section, offset, pieceToken), part.ContentTransferEncoding, destination, MailAttachmentPieces.PIECE_BYTES, token);
    }

    /// <summary>
    /// Whether a name can become a folder below a parent with this hierarchy delimiter.
    /// </summary>
    /// <param name="name">The name, without leading or trailing whitespace.</param>
    /// <param name="directorySeparator">The hierarchy delimiter of the server, or the null character when it has none.</param>
    public static bool IsValidFolderName(string name, char directorySeparator)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > MAX_FOLDER_NAME_LENGTH || name != name.Trim())
            return false;

        if (name.Any(char.IsControl) || name.IndexOfAny(LIST_WILDCARDS) >= 0)
            return false;

        return directorySeparator is '\0' || !name.Contains(directorySeparator);
    }

    /// <summary>
    /// Which failure an exception of the IMAP client stands for.
    /// </summary>
    /// <returns>The failure, or null when the exception is none of the connection, e.g., a cancellation by the user.</returns>
    internal static MailboxConnectionFailure? Classify(Exception exception, CancellationToken token) => exception switch
    {
        OperationCanceledException when token.IsCancellationRequested => null,

        AuthenticationException or SaslException => MailboxConnectionFailure.AUTHENTICATION_FAILED,
        SslHandshakeException => MailboxConnectionFailure.TLS_FAILED,

        // A timeout may surface as any of these, a cancellation the user never asked for included:
        SocketException or IOException or TimeoutException or OperationCanceledException => MailboxConnectionFailure.NETWORK_UNAVAILABLE,

        // The server ended the connection some time ago, which only the next command noticed:
        ServiceNotConnectedException => MailboxConnectionFailure.NETWORK_UNAVAILABLE,

        ProtocolException or CommandException or FolderNotFoundException => MailboxConnectionFailure.SERVER_ERROR,

        _ => null,
    };

    /// <summary>
    /// What a folder is for, from the attributes the server lists it with.
    /// </summary>
    /// <remarks>
    /// A folder may carry more than one of them. The trash and the junk folder come first, since the
    /// synchronization leaves them out, and then the folders AI Studio writes to.
    /// </remarks>
    internal static MailFolderSpecialUse ToSpecialUse(FolderAttributes attributes)
    {
        if (attributes.HasFlag(FolderAttributes.Trash))
            return MailFolderSpecialUse.TRASH;

        if (attributes.HasFlag(FolderAttributes.Junk))
            return MailFolderSpecialUse.JUNK;

        if (attributes.HasFlag(FolderAttributes.Sent))
            return MailFolderSpecialUse.SENT;

        if (attributes.HasFlag(FolderAttributes.Drafts))
            return MailFolderSpecialUse.DRAFTS;

        if (attributes.HasFlag(FolderAttributes.All))
            return MailFolderSpecialUse.ALL;

        if (attributes.HasFlag(FolderAttributes.Archive))
            return MailFolderSpecialUse.ARCHIVE;

        if (attributes.HasFlag(FolderAttributes.Flagged))
            return MailFolderSpecialUse.FLAGGED;

        if (attributes.HasFlag(FolderAttributes.Important))
            return MailFolderSpecialUse.IMPORTANT;

        return MailFolderSpecialUse.NONE;
    }

    /// <summary>
    /// Reads the state the server told of a folder, once it was asked for.
    /// </summary>
    /// <remarks>
    /// Zero is no UIDVALIDITY, so it means that the server left the folder out of its answer. With
    /// LIST-STATUS, it may do so without an error, e.g., for a folder which cannot hold mails.
    /// </remarks>
    /// <returns>The state, or null when the server did not tell it.</returns>
    private MailFolderState? ReadToldState(IMailFolder folder) => folder.UidValidity is 0 ? null : this.ReadState(folder);

    private MailFolderState ReadState(IMailFolder folder) => new(
        folder.UidValidity,
        folder.UidNext is { IsValid: true } uidNext ? uidNext.Id : null,
        this.SupportsChangeTracking && folder.HighestModSeq > 0 ? (long)folder.HighestModSeq : null,
        folder.Count,
        folder.Unread);

    private IMailFolder GetOpenFolder() => this.openFolder is { IsOpen: true } folder
        ? folder
        : throw new InvalidOperationException("No folder is open. Call OpenFolderAsync first.");

    /// <summary>
    /// Closes the open folder, when there is one, and leaves every mail in it.
    /// </summary>
    /// <remarks>
    /// IMAP has two ways to close a folder, and the older one (CLOSE) deletes the mails which were
    /// marked for it. That one is never used. For a server without the other one (UNSELECT), the folder
    /// is closed only on this side, and stays open there until the next one is opened.
    /// </remarks>
    private async Task CloseOpenFolderAsync(CancellationToken token)
    {
        var folder = this.openFolder;
        this.openFolder = null;
        if (folder is { IsOpen: true })
            await folder.CloseAsync(false, token);
    }

    /// <summary>
    /// Whether mails came into a folder or left it since the caller asked about it last.
    /// </summary>
    /// <remarks>
    /// Opening a folder tells no more than that for certain: how many mails are unread is missing, cf.
    /// OpenFolderAsync. UIDNEXT may be missing as well, and then says nothing.
    /// </remarks>
    private static bool IsAnotherMailCount(MailFolderState state, MailFolderState? knownState) =>
        knownState is not null &&
        (state.UidValidity != knownState.UidValidity ||
         state.MessageCount != knownState.MessageCount ||
         (state.UidNext is not null && knownState.UidNext is not null && state.UidNext != knownState.UidNext));

    /// <summary>
    /// Waits until the server announces a change in the open folder, for a limited time.
    /// </summary>
    /// <remarks>
    /// At the end of the wait, the server has to answer once more, and the IMAP client would wait for
    /// that answer forever. A server which does not send it loses the connection.
    /// </remarks>
    /// <returns>True when the server announced a change, false when the wait ended without one.</returns>
    private async Task<bool> WaitForAnnouncementAsync(TimeSpan duration, CancellationToken stopToken)
    {
        using var endSource = CancellationTokenSource.CreateLinkedTokenSource(stopToken);
        endSource.CancelAfter(duration);

        // First the wait itself, and then the time the server has to answer that it is over:
        var waiting = this.client.CreateIdleSession().WaitForChangesAsync(endSource.Token);
        await Task.WhenAny(waiting, Task.Delay(Timeout.InfiniteTimeSpan, endSource.Token));
        try
        {
            await waiting.WaitAsync(this.AnswerLimit);
            return true;
        }
        catch (TimeoutException) when (!waiting.IsCompleted)
        {
            //
            // Only closing the connection ends the client's wait. It then fails some time later, and
            // nobody is left to look at the exception:
            //
            _ = waiting.ContinueWith(static task => task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            await this.client.DisconnectAsync(false, CancellationToken.None);
            throw;
        }
        catch (OperationCanceledException) when (endSource.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>
    /// Fetches from the open folder, a limited number of UIDs per command.
    /// </summary>
    private async Task<IReadOnlyList<IMessageSummary>> FetchAsync(IReadOnlyCollection<long> uids, IFetchRequest request, CancellationToken token)
    {
        var folder = this.GetOpenFolder();
        var summaries = new List<IMessageSummary>(uids.Count);

        try
        {
            foreach (var batch in uids.Order().Chunk(MAX_UIDS_PER_FETCH))
                summaries.AddRange(await folder.FetchAsync(ToUidSet(batch), request, token));
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Fetching mails failed: {failure}.", e);
        }

        return summaries;
    }

    private static async Task<Stream> FetchAttachmentPieceAsync(IMailFolder folder, UniqueId uid, string section, long offset, CancellationToken token)
    {
        try
        {
            return await folder.GetStreamAsync(uid, section, offset, MailAttachmentPieces.PIECE_BYTES, token);
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Fetching an attachment failed: {failure}.", e);
        }
    }

    private async Task<string?> FetchTextPartAsync(UniqueId uid, BodyPartText? part, CancellationToken token)
    {
        if (part is null || part.Octets > MAX_TEXT_PART_BYTES)
            return null;

        var entity = await this.GetOpenFolder().GetBodyPartAsync(uid, part, token);
        return entity is TextPart textPart ? textPart.Text : null;
    }

    /// <summary>
    /// Opens the encrypted connection to the server, without signing in.
    /// </summary>
    private async Task ConnectToServerAsync(string idnHost, int port, SecureSocketOptions socketOptions, CancellationToken token)
    {
        this.client.ServerCertificateValidationCallback = ExternalHttpClientTimeout.CreateServerCertificateValidationCallback(idnHost, ExternalHttpTrustPolicy.ALLOW_CUSTOM_ROOTS_WHEN_HOST_WHITELISTED);
        try
        {
            await this.client.ConnectAsync(idnHost, port, socketOptions, token);
        }
        catch (NotSupportedException e)
        {
            // Thrown when the server does not offer STARTTLS. The connection never goes on without it:
            throw new MailboxConnectionException(MailboxConnectionFailure.TLS_FAILED, "The IMAP server does not offer STARTTLS.", e);
        }
        catch (Exception e) when (Classify(e, token) is { } failure)
        {
            throw new MailboxConnectionException(failure, $"Connecting to the IMAP server failed: {failure}.", e);
        }
    }

    /// <summary>
    /// Prepares the username and the password for one sign-in in the encoding of the mailbox, cf. MailServerPolicy.GetPasswordEncoding.
    /// </summary>
    /// <remarks>
    /// A sign-in in bytes which are not the password counts as a failed attempt, just like a wrong
    /// password. So nothing may be sent when the encoding cannot carry the username and the password:
    /// when it lacks one of their characters, e.g., Windows-1252 has no ẞ, and when the server does not
    /// offer PLAIN and the encoding is not UTF-8, since MailKit sends the LOGIN command in UTF-8,
    /// whatever encoding it is handed. Text in ASCII has the same bytes in every encoding a mailbox
    /// may use, cf. MailboxPasswordEncoding, so it goes through the LOGIN command as well.
    /// </remarks>
    /// <param name="encoding">The encoding of the mailbox.</param>
    /// <param name="username">The username.</param>
    /// <param name="password">The password.</param>
    /// <param name="offersPlain">Whether the server offers the SASL mechanism PLAIN.</param>
    /// <param name="preparedUsername">The username to sign in with.</param>
    /// <param name="preparedPassword">The password to sign in with.</param>
    /// <returns>Whether the sign-in may go ahead.</returns>
    internal static bool TryPrepareSignIn(MailboxPasswordEncoding encoding, string username, string password, bool offersPlain, out string preparedUsername, out string preparedPassword)
    {
        preparedPassword = password;
        if (!encoding.TryPrepare(username, out preparedUsername) || !encoding.TryPrepare(password, out preparedPassword))
            return false;

        return offersPlain || encoding.IsUtf8 || !MailboxPasswordEncoding.DependsOnEncoding(preparedUsername, preparedPassword);
    }

    /// <summary>
    /// Signs in once, with a username and a password which TryPrepareSignIn prepared.
    /// </summary>
    private async Task SignInAsync(Encoding textEncoding, string username, string password, bool offersPlain, CancellationToken token)
    {
        if (offersPlain)
        {
            await this.client.AuthenticateAsync(new SaslMechanismPlain(textEncoding, username, password), token);
            return;
        }

        if (this.client.Capabilities.Contains(ImapCapability.LoginDisabled))
            throw new MailboxConnectionException(MailboxConnectionFailure.SERVER_ERROR, "The IMAP server offers no way to sign in with a password.");

        //
        // With no mechanism left to try, the client signs in with the LOGIN command alone, always in
        // UTF-8, cf. TryPrepareSignIn:
        //
        this.client.AuthenticationMechanisms.Clear();
        await this.client.AuthenticateAsync(username, password, token);
    }

    private static bool TryGetSocketOptions(MailboxTransportSecurity transportSecurity, out SecureSocketOptions socketOptions)
    {
        //
        // Never StartTlsWhenAvailable or Auto: both carry on without encryption when the server
        // does not offer it, and the password would travel in plain text.
        //
        socketOptions = transportSecurity switch
        {
            MailboxTransportSecurity.SSL_ON_CONNECT => SecureSocketOptions.SslOnConnect,
            MailboxTransportSecurity.STARTTLS => SecureSocketOptions.StartTls,

            _ => SecureSocketOptions.None,
        };

        return socketOptions is not SecureSocketOptions.None;
    }

    private static MailServerFolder ToServerFolder(IMailFolder folder) => new(
        folder.FullName,
        folder.Name,
        folder.ParentFolder?.FullName ?? string.Empty,
        folder.DirectorySeparator,
        ToSpecialUse(folder.Attributes),
        folder.Attributes.HasFlag(FolderAttributes.Inbox) || folder.FullName.Equals("INBOX", StringComparison.OrdinalIgnoreCase),
        !folder.Attributes.HasFlag(FolderAttributes.NoSelect));

    #region Implementation of IAsyncDisposable

    public async ValueTask DisposeAsync()
    {
        if (this.client.IsConnected)
        {
            using var timeout = new CancellationTokenSource(DISCONNECT_TIMEOUT);
            try
            {
                await this.client.DisconnectAsync(true, timeout.Token);
            }
            catch (Exception e) when (Classify(e, CancellationToken.None) is not null)
            {
                // The connection closes either way, and nothing waits for the goodbye.
            }
        }

        this.client.Dispose();
    }

    #endregion
}