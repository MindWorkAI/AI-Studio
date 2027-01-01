using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// A whole mailbox on a ScriptedImapServer, for tests which sync it several times and change it in between.
/// </summary>
/// <remarks>
/// It answers what a sync asks: which folders there are, how they stand, which mails belong into the
/// index, and their contents. The search leaves out a mail only when the test says when it arrived. The
/// mailbox outlasts the servers, since each sync connects anew.<br/><br/>
/// It also carries out changes: flags, moving mails with the commands its capabilities allow, and
/// creating and renaming folders. It knows neither CLOSE nor EXPUNGE without UIDs, since both remove mails
/// nobody named, nor DELETE, which removes a folder together with its mails. AI Studio must never send them.
/// </remarks>
/// <param name="capabilities">What its server offers, separated by spaces. LIST-STATUS and CONDSTORE decide what it tells about the folders, MOVE and UIDPLUS how it moves mails.</param>
internal sealed partial class ScriptedMailbox(string capabilities)
{
    private const string NO_SUCH_FOLDER = "NO [NONEXISTENT] No such folder";

    // Replaced as a whole, since a server may read it on another thread:
    private volatile IReadOnlyList<ScriptedMailFolder> folders = [];

    private readonly bool tracksChanges = capabilities.Contains("CONDSTORE", StringComparison.Ordinal);

    private readonly bool knowsMove = capabilities.Split(' ').Contains("MOVE");

    private readonly bool knowsUidPlus = capabilities.Split(' ').Contains("UIDPLUS");

    private readonly ConcurrentDictionary<string, bool> subscribedFolders = new(StringComparer.Ordinal);

    private long nextUidValidity = 100;

    /// <summary>
    /// Whether the server tells the new UIDs of moved mails (COPYUID). It need not for every folder.
    /// </summary>
    public bool TellsNewUids { get; set; } = true;

    /// <summary>
    /// Whether nobody who wants to change mails reaches the server. A sync still does.
    /// </summary>
    public bool RefusesConnections { get; set; }

    /// <summary>
    /// Whether the server lets nobody subscribe to a folder.
    /// </summary>
    public bool RefusesSubscriptions { get; set; }

    /// <summary>
    /// Whether the server lets nobody create a folder, nor rename one.
    /// </summary>
    public bool RefusesNewFolders { get; set; }

    /// <summary>
    /// Whether the UIDs of a folder are void once it got another name. A server may do so, although most do not.
    /// </summary>
    public bool RenamingVoidsUids { get; set; }

    public IReadOnlyList<ScriptedMailFolder> Folders => this.folders;

    /// <summary>
    /// The names of the folders somebody subscribed to. A server keeps them apart from the folders, so a name may outlast its folder.
    /// </summary>
    public IEnumerable<string> SubscribedFolders => this.subscribedFolders.Keys;

    /// <summary>
    /// What happens before the server carries out a command which changes mails or folders. An IOException stands for a connection which breaks before the command arrives.
    /// </summary>
    public Action<string>? BeforeChange { get; set; }

    /// <summary>
    /// What happens once the server carried out such a command, but before it says so. An IOException stands for a connection which breaks in between.
    /// </summary>
    public Action<string>? AfterChange { get; set; }

    /// <summary>
    /// Adds a folder.
    /// </summary>
    /// <param name="name">The name of the folder as the server writes it, i.e., beyond ASCII in the encoding of IMAP.</param>
    /// <param name="attributes">What the server says about the folder.</param>
    /// <returns>The folder, to put mails into.</returns>
    public ScriptedMailFolder AddFolder(string name, string attributes = @"\HasNoChildren")
    {
        var folder = new ScriptedMailFolder(name, attributes);
        this.folders = [..this.folders, folder];
        return folder;
    }

    /// <summary>
    /// Deletes a folder together with its mails.
    /// </summary>
    /// <param name="folder">The folder.</param>
    public void DeleteFolder(ScriptedMailFolder folder) => this.folders = this.folders.Where(otherFolder => otherFolder != folder).ToList();

    /// <summary>
    /// Gives a folder another name, and its subfolders along with it. The subscriptions keep the old names, as on most servers.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="newName">Its new name as the server writes it, with the path.</param>
    public void RenameFolder(ScriptedMailFolder folder, string newName)
    {
        var oldName = folder.Name;
        foreach (var renamedFolder in this.folders.Where(otherFolder => otherFolder == folder || otherFolder.Name.StartsWith($"{oldName}/", StringComparison.Ordinal)))
        {
            renamedFolder.Name = newName + renamedFolder.Name[oldName.Length..];
            if (this.RenamingVoidsUids)
                renamedFolder.UidValidity = this.nextUidValidity++;
        }
    }

    /// <summary>
    /// Lets the user subscribe to a folder in another mail program.
    /// </summary>
    /// <param name="name">The name of the folder as the server writes it.</param>
    public void Subscribe(string name) => this.subscribedFolders[name] = true;

    /// <summary>
    /// Makes the server for one connection to the mailbox.
    /// </summary>
    /// <param name="folderToWaitFor">The folder before whose first opening something happens, or null.</param>
    /// <param name="beforeOpening">What happens then, e.g., a mail which arrives. An IOException stands for a connection which breaks.</param>
    /// <returns>The server, for a single connection.</returns>
    public ScriptedImapServer CreateServer(ScriptedMailFolder? folderToWaitFor = null, Action? beforeOpening = null)
    {
        var server = new ScriptedImapServer(capabilities);
        ScriptedMailFolder? openFolder = null;

        // A client which does not know a folder yet asks for it by its name:
        server.Answer("LIST \"\" ", command => this.folders.Where(folder => folder.Name == GetArguments(command)[2]).Select(List).ToList());
        server.Answer("LIST \"\" \"*\"", command => this.folders
            .SelectMany(folder => command.Contains("STATUS (", StringComparison.Ordinal) ? [List(folder), folder.Status(this.tracksChanges)] : new[] { List(folder) })
            .ToList());

        server.Answer("STATUS ", command => [this.Find(command)?.Status(this.tracksChanges) ?? NO_SUCH_FOLDER]);
        server.Answer("EXAMINE ", command =>
        {
            openFolder = this.Find(command);
            if (openFolder is null)
                return [NO_SUCH_FOLDER];

            if (openFolder == folderToWaitFor && beforeOpening is { } action)
            {
                beforeOpening = null;
                action();
            }

            return openFolder.Examine(this.tracksChanges);
        });

        server.Answer("SELECT ", command =>
        {
            openFolder = this.Find(command);
            return openFolder?.Select(this.tracksChanges) ?? [NO_SUCH_FOLDER];
        });

        server.Answer("UID SEARCH ", command => [$"* SEARCH {string.Join(' ', openFolder!.Mails.Where(mail => IsFound(mail, command)).Select(mail => mail.Uid))}"]);
        server.Answer("UID FETCH ", command => openFolder!.Mails
            .Select((mail, index) => (Mail: mail, Number: index + 1))
            .Where(entry => IsAskedFor(entry.Mail.Uid, GetArguments(command)[2]))
            .Select(entry => $"* {entry.Number} FETCH ({string.Join(' ', Fetch(entry.Mail, command))})")
            .ToList());

        this.AnswerChanges(server, () => openFolder!);
        this.AnswerFolderChanges(server);
        return server;
    }

    /// <summary>
    /// Lets the server carry out the commands which change mails, as far as its capabilities name them.
    /// </summary>
    private void AnswerChanges(ScriptedImapServer server, Func<ScriptedMailFolder> getOpenFolder)
    {
        AnswerChange("UID STORE ", (folder, uids, words) =>
        {
            var flags = string.Join(' ', words.Skip(4)).Trim('(', ')').Split(' ', StringSplitOptions.RemoveEmptyEntries);
            folder.Store(uids, flags, words[3].StartsWith('+'));
            return [];
        });

        if (this.knowsUidPlus)
            AnswerChange("UID EXPUNGE ", (folder, uids, _) => folder.RefusesExpunge ? ["NO [NOPERM] Not allowed"] : folder.Expunge(folder.Mails.Where(mail => uids.Contains(mail.Uid) && mail.Flags.Contains(@"\Deleted", StringComparison.Ordinal)).Select(mail => mail.Uid).ToList()));

        AnswerChange("UID COPY ", (folder, uids, words) => this.FindTarget(words) is { } target
            ? [$"OK {this.DescribeCopies(folder.CopyTo(uids, target), target)}Copied"]
            : [NO_SUCH_FOLDER]);

        if (this.knowsMove)
            AnswerChange("UID MOVE ", (folder, uids, words) => this.FindTarget(words) is { } target
                ? [$"* OK {this.DescribeCopies(folder.CopyTo(uids, target), target)}Moved", ..folder.KeepsMovedMails ? [] : folder.Expunge(uids)]
                : [NO_SUCH_FOLDER]);

        return;

        void AnswerChange(string commandStart, Func<ScriptedMailFolder, IReadOnlyCollection<long>, string[], IReadOnlyList<string>> change) => server.Answer(commandStart, command =>
        {
            this.BeforeChange?.Invoke(command);
            var words = GetArguments(command);
            var folder = getOpenFolder();
            var lines = change(folder, folder.Mails.Select(mail => mail.Uid).Where(uid => IsAskedFor(uid, words[2])).ToList(), words);
            this.AfterChange?.Invoke(command);
            return lines;
        });
    }

    /// <summary>
    /// Lets the server carry out the commands which change folders.
    /// </summary>
    private void AnswerFolderChanges(ScriptedImapServer server)
    {
        server.Answer("CREATE ", command =>
        {
            this.BeforeChange?.Invoke(command);
            if (this.RefusesNewFolders)
                return ["NO [NOPERM] Not allowed"];

            if (this.Find(command) is not null)
                return ["NO [ALREADYEXISTS] The folder exists"];

            this.AddFolder(GetArguments(command)[1]).UidValidity = this.nextUidValidity++;
            this.AfterChange?.Invoke(command);
            return [];
        });

        server.Answer("RENAME ", command =>
        {
            this.BeforeChange?.Invoke(command);
            if (this.RefusesNewFolders)
                return ["NO [NOPERM] Not allowed"];

            if (this.Find(command) is not { } folder)
                return [NO_SUCH_FOLDER];

            var newName = GetArguments(command)[2];
            if (this.folders.Any(otherFolder => otherFolder.Name == newName))
                return ["NO [ALREADYEXISTS] The folder exists"];

            this.RenameFolder(folder, newName);
            this.AfterChange?.Invoke(command);
            return [];
        });

        server.Answer("SUBSCRIBE ", command =>
        {
            if (this.RefusesSubscriptions)
                return ["NO Not allowed"];

            this.Subscribe(GetArguments(command)[1]);
            return [];
        });

        server.Answer("UNSUBSCRIBE ", command =>
        {
            this.subscribedFolders.TryRemove(GetArguments(command)[1], out _);
            return [];
        });

        // Both list a name somebody subscribed to even when its folder is gone:
        server.Answer("LSUB ", _ => this.SubscribedFolders.Select(name => $"""* LSUB () "/" "{name}" """).ToList());
        server.Answer("LIST (SUBSCRIBED) ", _ => this.SubscribedFolders
            .Select(name => $"""* LIST (\Subscribed {this.folders.FirstOrDefault(folder => folder.Name == name)?.Attributes ?? @"\NonExistent"}) "/" "{name}" """)
            .ToList());
    }

    private ScriptedMailFolder? FindTarget(string[] words) => this.folders.SingleOrDefault(folder => folder.Name == words[3]);

    private string DescribeCopies(IReadOnlyDictionary<long, long> newUids, ScriptedMailFolder target) => this.TellsNewUids && this.knowsUidPlus && newUids.Count > 0
        ? $"[COPYUID {target.UidValidity} {string.Join(',', newUids.Keys)} {string.Join(',', newUids.Values)}] "
        : string.Empty;

    private static string List(ScriptedMailFolder folder) => $"""* LIST ({folder.Attributes}) "/" "{folder.Name}" """;

    private ScriptedMailFolder? Find(string command) => this.folders.SingleOrDefault(folder => folder.Name == GetArguments(command)[1]);

    /// <summary>
    /// Splits a command into its words. One in quotation marks may contain spaces, and comes without the marks.
    /// </summary>
    private static string[] GetArguments(string command) => Argument().Matches(command).Select(match => match.Value.Trim('"')).ToArray();

    private static bool IsAskedFor(long uid, string uidSet) => uidSet.Split(',')
        .Select(range => range.Split(':').Select(bound => long.Parse(bound, CultureInfo.InvariantCulture)).ToList())
        .Any(bounds => uid >= bounds.Min() && uid <= bounds.Max());

    /// <summary>
    /// Whether a mail arrived since the day the search names, or is flagged.
    /// </summary>
    private static bool IsFound(ScriptedMail mail, string command) =>
        mail.ReceivedAt is not { } receivedAt
        || mail.Flags.Contains(@"\Flagged", StringComparison.Ordinal)
        || SearchedDay().Match(command) is not { Success: true } match
        || receivedAt.UtcDateTime.Date >= DateTime.Parse(match.Groups["day"].Value, CultureInfo.InvariantCulture);

    private static IEnumerable<string> Fetch(ScriptedMail mail, string command)
    {
        yield return $"UID {mail.Uid}";
        if (command.Contains("FLAGS", StringComparison.Ordinal))
            yield return $"FLAGS ({mail.Flags})";

        if (command.Contains("INTERNALDATE", StringComparison.Ordinal))
            yield return $"INTERNALDATE \"{mail.ReceivedAt?.ToString("dd-MMM-yyyy HH:mm:ss +0000", CultureInfo.InvariantCulture) ?? "29-Dec-2026 09:00:05 +0100"}\"";

        if (command.Contains("RFC822.SIZE", StringComparison.Ordinal))
            yield return $"RFC822.SIZE {mail.Headers.Length + mail.Body.Length}";

        if (command.Contains("BODYSTRUCTURE", StringComparison.Ordinal))
            yield return $"BODYSTRUCTURE {mail.Structure}";

        // For a mail which consists of its text alone, the client asks for the empty section, i.e., the whole mail:
        foreach (var request in SectionRequest().Matches(command).Cast<Match>())
        {
            var content = mail.GetSection(request.Groups["section"].Value);
            var name = $"BODY[{request.Groups["section"].Value}]";
            if (request.Groups["offset"] is { Success: true, Value: var offset })
            {
                name += $"<{offset}>";
                content = new string(content.Skip(int.Parse(offset, CultureInfo.InvariantCulture)).Take(int.Parse(request.Groups["length"].Value, CultureInfo.InvariantCulture)).ToArray());
            }

            yield return $"{name} {Literal(content)}";
        }
    }

    [GeneratedRegex(@"BODY\.PEEK\[(?<section>[^\]]*)\](?:<(?<offset>\d+)\.(?<length>\d+)>)?")]
    private static partial Regex SectionRequest();

    [GeneratedRegex("""
        "[^"]*"|[^\s"]+
        """)]
    private static partial Regex Argument();

    [GeneratedRegex(@"SINCE (?<day>\S+)")]
    private static partial Regex SearchedDay();

    private static string Literal(string text) => $"{{{Encoding.UTF8.GetByteCount(text)}}}\r\n{text}";
}