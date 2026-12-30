using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// A whole mailbox on a ScriptedImapServer, for tests which sync it several times and change it in between.
/// </summary>
/// <remarks>
/// It answers what a sync asks: which folders there are, how they stand, which mails belong into the
/// index, and their contents. The search finds every mail, whatever the period. The mailbox outlasts
/// the servers, since each sync connects anew.
/// </remarks>
/// <param name="capabilities">What its server offers, separated by spaces. LIST-STATUS and CONDSTORE decide what it tells about the folders.</param>
internal sealed partial class ScriptedMailbox(string capabilities)
{
    private const string NO_SUCH_FOLDER = "NO [NONEXISTENT] No such folder";

    // Replaced as a whole, since a server may read it on another thread:
    private volatile IReadOnlyList<ScriptedMailFolder> folders = [];

    private readonly bool tracksChanges = capabilities.Contains("CONDSTORE", StringComparison.Ordinal);

    /// <summary>
    /// Adds a folder.
    /// </summary>
    /// <param name="name">The name of the folder, in ASCII and without spaces.</param>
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
    /// Makes the server for one connection to the mailbox.
    /// </summary>
    /// <param name="folderToWaitFor">The folder before whose first opening something happens, or null.</param>
    /// <param name="beforeOpening">What happens then, e.g., a mail which arrives. An IOException stands for a connection which breaks.</param>
    /// <returns>The server, for a single connection.</returns>
    public ScriptedImapServer CreateServer(ScriptedMailFolder? folderToWaitFor = null, Action? beforeOpening = null)
    {
        var server = new ScriptedImapServer(capabilities);
        ScriptedMailFolder? openFolder = null;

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

        server.Answer("UID SEARCH ", _ => [$"* SEARCH {string.Join(' ', openFolder!.Mails.Select(mail => mail.Uid))}"]);
        server.Answer("UID FETCH ", command => openFolder!.Mails
            .Select((mail, index) => (Mail: mail, Number: index + 1))
            .Where(entry => IsAskedFor(entry.Mail.Uid, command.Split(' ')[2]))
            .Select(entry => $"* {entry.Number} FETCH ({string.Join(' ', Fetch(entry.Mail, command))})")
            .ToList());

        return server;
    }

    private static string List(ScriptedMailFolder folder) => $"""* LIST ({folder.Attributes}) "/" {folder.Name}""";

    private ScriptedMailFolder? Find(string command) => this.folders.SingleOrDefault(folder => folder.Name == command.Split(' ')[1].Trim('"'));

    private static bool IsAskedFor(long uid, string uidSet) => uidSet.Split(',')
        .Select(range => range.Split(':').Select(bound => long.Parse(bound, CultureInfo.InvariantCulture)).ToList())
        .Any(bounds => uid >= bounds.Min() && uid <= bounds.Max());

    private static IEnumerable<string> Fetch(ScriptedMail mail, string command)
    {
        yield return $"UID {mail.Uid}";
        if (command.Contains("FLAGS", StringComparison.Ordinal))
            yield return $"FLAGS ({mail.Flags})";

        if (command.Contains("INTERNALDATE", StringComparison.Ordinal))
            yield return "INTERNALDATE \"29-Dec-2026 09:00:05 +0100\"";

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

    private static string Literal(string text) => $"{{{Encoding.UTF8.GetByteCount(text)}}}\r\n{text}";
}