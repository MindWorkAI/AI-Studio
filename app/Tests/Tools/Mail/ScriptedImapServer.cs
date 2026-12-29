using System.Buffers;
using System.IO.Pipelines;
using System.Text;

using MailKit.Net.Imap;
using MailKit.Security;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// An IMAP server for tests, which answers the commands of a real IMAP client from a script.
/// </summary>
/// <remarks>
/// It lives in memory: the client reads and writes a stream instead of a network connection, so no
/// test needs a port, a certificate, or an account. It answers signing in, listing the inbox, and
/// signing out by itself, and refuses every command nobody gave it an answer for. The text of the
/// answers is what a server sends, so a test shows at a glance which behavior it is about.<br/><br/>
/// Commands arrive as a single line each. A command which carries a literal, such as a username
/// beyond ASCII in LOGIN, is not supported.
/// </remarks>
internal sealed class ScriptedImapServer
{
    private const string LINE_END = "\r\n";

    private readonly Pipe answers = new(new PipeOptions(pauseWriterThreshold: 0));
    private readonly List<ScriptedAnswer> script = [];
    private readonly List<string> commands = [];
    private readonly StringBuilder pendingInput = new();
    private readonly string capabilities;

    /// <param name="capabilities">What the server offers before the sign-in, separated by spaces.</param>
    /// <param name="capabilitiesAfterSignIn">What it offers after the sign-in. Null when that is the same.</param>
    public ScriptedImapServer(string capabilities, string? capabilitiesAfterSignIn = null)
    {
        this.capabilities = capabilities;

        this.Answer("CAPABILITY", $"* CAPABILITY {capabilities}");
        this.Answer("AUTHENTICATE PLAIN", $"OK [CAPABILITY {capabilitiesAfterSignIn ?? capabilities}] Signed in");
        this.Answer("NAMESPACE", """* NAMESPACE (("" "/")) NIL NIL""");
        this.Answer("LIST \"\" \"INBOX\"", """* LIST (\HasNoChildren) "/" "INBOX" """);
        this.Answer("LOGOUT", "* BYE Goodbye");
    }

    /// <summary>
    /// One entry of the script.
    /// </summary>
    /// <param name="CommandStart">How the command begins, without its tag.</param>
    /// <param name="GetLines">What the server answers, asked anew for every command, which it gets without its tag.</param>
    private sealed record ScriptedAnswer(string CommandStart, Func<string, IReadOnlyList<string>> GetLines);

    /// <summary>
    /// The commands which arrived so far, without their tags.
    /// </summary>
    public IReadOnlyList<string> Commands => this.commands;

    /// <summary>
    /// Sets what the server answers to a command. A later entry takes precedence over an earlier one.
    /// </summary>
    /// <param name="commandStart">How the command begins, without its tag, e.g., "STATUS INBOX".</param>
    /// <param name="lines">The lines of the answer, without line breaks. The last one is the result of the command, e.g., "NO Not now", unless it starts with an asterisk; the server then reports success on its own. A space at the end is left out, since a raw string literal cannot end with a quotation mark.</param>
    public void Answer(string commandStart, params string[] lines) => this.Answer(commandStart, _ => lines);

    /// <param name="commandStart">How the command begins, without its tag.</param>
    /// <param name="getLines">Tells the lines of the answer each time such a command arrives, as above. It gets the whole command, without its tag.</param>
    public void Answer(string commandStart, Func<string, IReadOnlyList<string>> getLines) => this.script.Insert(0, new(commandStart, getLines));

    /// <summary>
    /// Forgets the commands which arrived so far, so that a test sees only the ones which follow.
    /// </summary>
    public void ForgetCommands() => this.commands.Clear();

    /// <summary>
    /// Connects an IMAP client to this server, without signing in.
    /// </summary>
    /// <returns>The client, which whoever gets it has to dispose.</returns>
    public async Task<ImapClient> ConnectAsync()
    {
        this.Send($"* OK [CAPABILITY {this.capabilities}] Ready");

        var client = new ImapClient();
        await client.ConnectAsync(new ServerStream(this), "imap.example.org", 143, SecureSocketOptions.None);
        return client;
    }

    private void Receive(ReadOnlySpan<byte> bytes)
    {
        this.pendingInput.Append(Encoding.UTF8.GetString(bytes));
        while (this.pendingInput.ToString() is var input && input.IndexOf(LINE_END, StringComparison.Ordinal) is var lineLength and >= 0)
        {
            this.pendingInput.Remove(0, lineLength + LINE_END.Length);
            this.Handle(input[..lineLength]);
        }
    }

    private void Handle(string line)
    {
        var tagLength = line.IndexOf(' ');
        var tag = line[..tagLength];
        var command = line[(tagLength + 1)..];
        this.commands.Add(command);

        var answer = this.script.FirstOrDefault(entry => command.StartsWith(entry.CommandStart, StringComparison.Ordinal));
        if (answer is null)
        {
            this.Send($"{tag} BAD The script has no answer for this command");
            return;
        }

        var lines = answer.GetLines(command).Select(answerLine => answerLine.TrimEnd()).ToList();
        var reportsSuccess = lines.Count is 0 || lines[^1].StartsWith('*');
        foreach (var untaggedLine in reportsSuccess ? lines : lines.SkipLast(1))
            this.Send(untaggedLine);

        this.Send(reportsSuccess ? $"{tag} OK Done" : $"{tag} {lines[^1]}");
    }

    private void Send(string line)
    {
        this.answers.Writer.Write(Encoding.UTF8.GetBytes(line + LINE_END));

        // Without a threshold, the pipe never makes a writer wait, so this completes at once:
        _ = this.answers.Writer.FlushAsync().AsTask();
    }

    /// <summary>
    /// The connection as the client sees it.
    /// </summary>
    private sealed class ServerStream(ScriptedImapServer server) : Stream
    {
        private readonly Stream answers = server.answers.Reader.AsStream();

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => this.answers.Read(buffer, offset, count);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => this.answers.ReadAsync(buffer, offset, count, cancellationToken);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => this.answers.ReadAsync(buffer, cancellationToken);

        public override void Write(byte[] buffer, int offset, int count) => server.Receive(buffer.AsSpan(offset, count));

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            server.Receive(buffer.AsSpan(offset, count));
            return Task.CompletedTask;
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            server.Receive(buffer.Span);
            return ValueTask.CompletedTask;
        }

        public override void Flush()
        {
        }

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}