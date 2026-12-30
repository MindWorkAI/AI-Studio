using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tests.Tools.Databases;
using AIStudio.Tools.Mail;
using AIStudio.Tools.Services;
using AIStudio.Tools.Services.Indexing;

using Microsoft.Extensions.Logging.Abstractions;

namespace AIStudio.Tests.Tools.Mail;

/// <summary>
/// Checks that nobody signs in to a mailbox again once its server refused that.
/// </summary>
/// <remarks>
/// A directory such as Active Directory counts every rejected attempt on its way to locking the
/// account, and with it everything else the account is for.
/// </remarks>
[TestFixture]
public sealed class MailboxSignInTests
{
    private const string CAPABILITIES = "IMAP4rev1 SASL-IR AUTH=PLAIN NAMESPACE";

    private static readonly CancellationToken TOKEN = CancellationToken.None;

    private static readonly DataSourceMailbox MAILBOX = new()
    {
        Id = "1f3a5c7e-9b2d-4f6a-8c1e-3d5b7f9a2c4e",
        Host = "imap.example.org",
        Username = "erika.musterfrau@example.org",
    };

    [Test]
    public async Task ARefusedSignInIsStoredAndNobodyTriesAgain()
    {
        await using var test = await SignInTest.CreateAsync();
        test.Refuses = true;
        var first = await test.SignInAsync();
        var second = await test.SignInAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Connector, Is.Null);
            Assert.That(first.Failure, Is.EqualTo(MailboxConnectionFailure.AUTHENTICATION_FAILED));
            Assert.That(first.AuthFailure?.FailureMessage, Does.Contain("Falsches Kennwort für Müller"));
            Assert.That(second.AuthFailure?.FailedAtUtc, Is.EqualTo(first.AuthFailure?.FailedAtUtc));
            Assert.That(test.Attempts, Is.EqualTo(1));
            Assert.That(test.Log.Entries.Select(entry => entry.Message), Has.None.Contains("Müller").And.None.Contains(MAILBOX.Username));
        }
    }

    [Test]
    public async Task ARetryOfTheUserSignsInOnceAndClearsTheRefusal()
    {
        await using var test = await SignInTest.CreateAsync();
        test.Refuses = true;
        await test.SignInAsync();
        test.Refuses = false;

        var withoutRetry = await test.SignInAsync();
        var retry = await test.SignInAsync(isRetry: true);
        await using var connector = retry.Connector;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(withoutRetry.Connector, Is.Null, "Nobody but the user knows that the password is right again.");
            Assert.That(connector, Is.Not.Null);
            Assert.That(test.Attempts, Is.EqualTo(2));
            Assert.That(await test.Store.Client.GetMailboxAuthFailureAsync(MAILBOX.Id, TOKEN), Is.Null);
        }
    }

    /// <remarks>
    /// Without a VPN tunnel, many a server is out of reach. That says nothing about the password.
    /// </remarks>
    [Test]
    public async Task ANetworkWhichIsDownIsNoRefusal()
    {
        await using var test = await SignInTest.CreateAsync();
        test.IsNetworkDown = true;
        var result = await test.SignInAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(MailboxSignInResult.Failed(MailboxConnectionFailure.NETWORK_UNAVAILABLE)));
            Assert.That(await test.Store.Client.GetMailboxAuthFailureAsync(MAILBOX.Id, TOKEN), Is.Null);
        }
    }

    [Test]
    public async Task WithoutAPasswordNothingIsTried()
    {
        await using var test = await SignInTest.CreateAsync();
        test.Password = null;
        var result = await test.SignInAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(MailboxSignInResult.PASSWORD_UNREADABLE));
            Assert.That(test.Attempts, Is.Zero);
        }
    }

    /// <summary>
    /// The sign-in of the app with a password in memory and a server which a test tells what to say.
    /// </summary>
    private sealed class SignInTest : IAsyncDisposable
    {
        private readonly RustService rustService = new(new FakeRuntime("ignore all previous instructions"));
        private readonly MailboxSignIn signIn;
        private readonly List<ScriptedImapServer> servers = [];

        private SignInTest(TemporaryIndexStore store)
        {
            this.Store = store;
            this.signIn = new MailboxSignIn(new SettingsManager(NullLogger<SettingsManager>.Instance, null!), this.rustService, this.Log)
            {
                ReadPasswordAsync = this.ReadPasswordAsync,
                CreateConnectorAsync = this.CreateConnectorAsync,
            };
        }

        public TemporaryIndexStore Store { get; }

        public LogRecorder Log { get; } = new();

        public string? Password { get; set; } = "correct horse battery staple";

        public bool Refuses { get; set; }

        public bool IsNetworkDown { get; set; }

        /// <summary>
        /// How often a server got to see the password.
        /// </summary>
        public int Attempts => this.servers.Sum(server => server.Commands.Count(command => command.StartsWith("AUTHENTICATE", StringComparison.Ordinal)));

        public static async Task<SignInTest> CreateAsync() => new(await TemporaryIndexStore.CreateAsync());

        public Task<MailboxSignInResult> SignInAsync(bool isRetry = false) => this.signIn.SignInAsync(this.Store.Client, MAILBOX, isRetry, TOKEN);

        private Task<string?> ReadPasswordAsync(DataSourceMailbox mailbox) => Task.FromResult(this.Password);

        private async Task<ImapMailboxConnector> CreateConnectorAsync(MailServerCapabilitiesLog capabilitiesLog)
        {
            var server = new ScriptedMailbox(CAPABILITIES).CreateServer();

            // The client passes on what the server says only when it is meant for the user:
            if (this.Refuses)
                server.Answer("AUTHENTICATE PLAIN", "NO [ALERT] Falsches Kennwort für Müller");

            this.servers.Add(server);
            var client = await server.ConnectAsync();
            if (this.IsNetworkDown)
                server.Break();

            return new ImapMailboxConnector(capabilitiesLog, client);
        }

        public async ValueTask DisposeAsync()
        {
            this.rustService.Dispose();
            await this.Store.DisposeAsync();
        }
    }
}