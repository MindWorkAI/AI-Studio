using AIStudio.Components;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Settings.DataModel;
using AIStudio.Tools.Databases;
using AIStudio.Tools.Databases.IndexStore;
using AIStudio.Tools.Mail;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Services;
using AIStudio.Tools.Validation;

using Microsoft.AspNetCore.Components;

using MudBlazor.Interfaces;
using MudBlazor.Utilities;

namespace AIStudio.Dialogs;

/// <summary>
/// Adds or edits a mailbox.
/// </summary>
/// <remarks>
/// Every connection test is exactly one sign-in, started by the user, in the encoding which
/// MailServerPolicy.GetPasswordEncoding decides on, like every other sign-in. AI Studio never tries
/// another encoding on its own: after a refused sign-in, it offers one, cf. SuggestedPasswordEncoding,
/// and the user decides. It offers none on the server of a well-known provider, cf. ShowsPasswordEncodingHint. The encoding of a successful test is stored along with the mailbox.<br/><br/>
/// The outcome of a test only touches the recorded sign-in failure of the mailbox when the test used
/// the settings, the encoding, and the password stored for it: a failure with a password the user is
/// still typing says nothing about the stored one, and neither does a success. A success in another
/// encoding clears the failure once the mailbox is saved with it, cf. Store.
/// </remarks>
public partial class DataSourceMailboxDialog : MSGComponentBase
{
    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;

    [Parameter]
    public bool IsEditing { get; set; }

    [Parameter]
    public DataSourceMailbox DataSource { get; set; }

    /// <summary>
    /// Whether the server, the username, and the folder of this mailbox must stay as they are.
    /// </summary>
    /// <remarks>
    /// Set once the index holds something for this mailbox. The embedding is not locked along with
    /// them: it can be changed, and DataSourceReindexWarning asks what that costs.
    /// </remarks>
    [Parameter]
    public bool LockSource { get; set; }

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private DataSourceEmbeddingService DataSourceEmbeddingService { get; init; } = null!;

    [Inject]
    private DatabaseClientProvider DatabaseClientProvider { get; init; } = null!;

    [Inject]
    private RustService RustService { get; init; } = null!;

    [Inject]
    private ILogger<DataSourceMailboxDialog> Logger { get; init; } = null!;

    /// <summary>
    /// Writes what the mail server can do with every connection test, but not again when creating a folder afterward.
    /// </summary>
    private MailServerCapabilitiesLog CapabilitiesLog => field ??= new(this.Logger);

    /// <summary>
    /// The confidence level a new mailbox starts with, which the user may change.
    /// </summary>
    /// <remarks>
    /// Mails are highly confidential. The default scheme gives every cloud provider this level, so everybody can use a new
    /// mailbox right away, while a scheme which trusts a provider less keeps the mails from it.
    /// </remarks>
    internal const ConfidenceLevel NEW_MAILBOX_CONFIDENCE_LEVEL = ConfidenceLevel.MEDIUM;

    /// <summary>
    /// How long a connection test may take, signing in and listing the folders included.
    /// </summary>
    private static readonly TimeSpan CONNECTION_TEST_TIMEOUT = TimeSpan.FromMinutes(2);

    private static readonly Dictionary<string, object?> SPELLCHECK_ATTRIBUTES = new();

    private readonly DataSourceValidation dataSourceValidation;

    /// <summary>
    /// The names of all data sources and mailboxes. A mailbox needs a name of its own among both.
    /// </summary>
    private List<string> UsedDataSourcesNames { get; set; } = [];

    private bool dataIsValid;
    private string[] dataIssues = [];
    private string dataSecretStorageIssue = string.Empty;
    private string dataEditingPreviousInstanceName = string.Empty;

    private uint dataNum;
    private string dataId = Guid.NewGuid().ToString();
    private string dataName = string.Empty;
    private string dataHost = string.Empty;
    private int dataPort = MailboxTransportSecurityExtensions.SSL_ON_CONNECT_PORT;
    private MailboxTransportSecurity dataTransportSecurity = MailboxTransportSecurity.SSL_ON_CONNECT;
    private string dataUsername = string.Empty;
    private string dataPassword = string.Empty;
    private MailboxPasswordEncoding dataPasswordEncoding = MailboxPasswordEncoding.DEFAULT;
    private string dataRootFolder = string.Empty;
    private bool dataIncludeSentAndDrafts = true;
    private string dataDeletionFolder = string.Empty;
    private MailboxMaxAge dataMaxAge = MailboxMaxAge.LAST_12_MONTHS;
    private bool dataIndexAttachments = true;
    private int dataMaxAttachmentSizeMegabytes = 10;
    private OutboundDataRestriction dataOutboundDataRestriction = OutboundDataRestriction.ONLY_CONFIGURED_SERVICES;
    private bool dataUserAcknowledgedCloudEmbedding;
    private string dataEmbeddingId = string.Empty;
    private int dataMaxChunkTokenLength;
    private int dataChunkOverlapTokenLength = DataSourceEmbeddingService.DEFAULT_CHUNK_OVERLAP_TOKEN_LENGTH;
    private ushort dataMaxMatches = 10;
    private ConfidenceLevel dataConfidenceLevel = NEW_MAILBOX_CONFIDENCE_LEVEL;
    private DateTimeOffset? dataUpdatesPausedSinceUtc;
    private bool showExpertSettings;
    private bool showServerDetails;
    private bool revalidateAfterRender;

    private IReadOnlyList<DataMailboxProvider> organizationProviders = [];
    private MailServerPolicy mailServerPolicy = MailServerPolicy.ANY_SERVER;
    private DataMailboxProvider? selectedOrganizationProvider;
    private MailboxProviderTemplate? selectedTemplate;
    private MailboxAuthFailure? authFailure;
    private string storedPassword = string.Empty;
    private ConnectionSettings? testedSettings;
    private MailboxConnectionFailure? testFailure;
    private bool isTestingConnection;
    private IReadOnlyList<MailServerFolder> serverFolders = [];
    private string folderIssue = string.Empty;
    private string newDeletionFolderIssue = string.Empty;

    // The language of the operating system, which tells the encoding to offer after a refused sign-in, cf. MailboxPasswordEncoding.Suggest:
    private string osLanguage = string.Empty;

    // We get the form reference from Blazor code to validate it manually:
    private MudForm form = null!;

    // The fields whose rules read other fields, see RevalidateDependentFields. The provider is only
    // rendered while the source can be changed:
    private MudSelect<string>? providerSelect;
    private MudSelect<string> embeddingSelect = null!;
    private MudSelect<ConfidenceLevel> confidenceLevelSelect = null!;
    private MudNumericField<int> maxChunkTokenLengthField = null!;
    private MudNumericField<int> chunkOverlapTokenLengthField = null!;

    public DataSourceMailboxDialog()
    {
        this.dataSourceValidation = new()
        {
            GetSelectedCloudEmbedding = () => this.SelectedCloudEmbedding,
            GetSelectedEmbeddingProvider = () => this.SelectedEmbedding,
            GetConfidenceLevel = () => this.dataConfidenceLevel,
            GetSettingsManager = () => this.SettingsManager,
            GetPreviousDataSourceName = () => this.dataEditingPreviousInstanceName,
            GetUsedDataSourceNames = () => this.UsedDataSourcesNames,
            GetSecretStorageIssue = () => this.dataSecretStorageIssue,
            GetTestedConnection = () => this.testedSettings == this.CurrentSettings,
            GetTestedConnectionResult = () => this.ConnectionTestSucceeded,
        };
    }

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        // Configure the spellchecking for the instance name input:
        this.SettingsManager.InjectSpellchecking(SPELLCHECK_ATTRIBUTES);

        // A mailbox and a data source must not share a name:
        this.UsedDataSourcesNames = this.SettingsManager.ConfigurationData.DataSources.Select(x => x.Name.ToLowerInvariant())
            .Concat(this.SettingsManager.ConfigurationData.Mailboxes.Select(x => x.Name.ToLowerInvariant()))
            .ToList();

        // When editing, we need to load the data:
        if (this.IsEditing)
        {
            this.dataEditingPreviousInstanceName = this.DataSource.Name.ToLowerInvariant();
            this.dataNum = this.DataSource.Num;
            this.dataId = this.DataSource.Id;
            this.dataName = this.DataSource.Name;
            this.dataHost = this.DataSource.Host;
            this.dataPort = this.DataSource.Port;
            this.dataTransportSecurity = this.DataSource.TransportSecurity;
            this.dataUsername = this.DataSource.Username;
            this.dataPasswordEncoding = this.DataSource.PasswordEncoding;
            this.dataRootFolder = this.DataSource.RootFolder;
            this.dataIncludeSentAndDrafts = this.DataSource.IncludeSentAndDrafts;
            this.dataDeletionFolder = this.DataSource.DeletionFolder;
            this.dataMaxAge = this.DataSource.MaxAge;
            this.dataIndexAttachments = this.DataSource.IndexAttachments;
            this.dataMaxAttachmentSizeMegabytes = this.DataSource.MaxAttachmentSizeMegabytes;
            this.dataOutboundDataRestriction = this.DataSource.OutboundDataRestriction;
            this.dataEmbeddingId = this.DataSource.EmbeddingId;
            this.dataMaxChunkTokenLength = this.DataSource.MaxChunkTokenLength;
            this.dataChunkOverlapTokenLength = this.DataSource.ChunkOverlapTokenLength;
            this.dataMaxMatches = this.DataSource.MaxMatches;
            this.dataConfidenceLevel = this.DataSource.ConfidenceLevel;
            this.dataUpdatesPausedSinceUtc = this.DataSource.UpdatesPausedSinceUtc;

            // A mail server of the organization goes first, see FitProviderSelection:
            this.selectedTemplate = MailboxProviderTemplates.FindByHost(this.DataSource.Host);

            var requestedSecret = await this.RustService.GetSecret(this.DataSource, SecretStoreType.DATA_SOURCE, isTrying: true);
            if (requestedSecret.Success)
            {
                this.storedPassword = await requestedSecret.Secret.Decrypt(Program.ENCRYPTION);
                this.dataPassword = this.storedPassword;
            }
            else
                this.dataSecretStorageIssue = string.Format(TA("Failed to load the password from the operating system. The message was: {0}. You might ignore this message and provide the password again."), requestedSecret.Issue);

            var indexStore = await this.DatabaseClientProvider.GetIndexStoreAsync();
            this.authFailure = await indexStore.GetMailboxAuthFailureAsync(this.dataId, CancellationToken.None);
        }

        this.ApplyOrganizationRules();
        this.osLanguage = await this.RustService.ReadUserLanguage();

        await base.OnInitializedAsync();

        // A configuration plugin may change what the organization allows while the dialog is open:
        this.ApplyFilters([], [ Event.CONFIGURATION_CHANGED ]);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Reset the validation when not editing and on the first render.
        // We don't want to show validation errors when the user opens the dialog.
        if (!this.IsEditing && firstRender)
            await this.form.ResetValidationAsync();

        // A check asked for in code waits until the fields hold their new values, cf. ToggleExpertSettings:
        if (this.revalidateAfterRender)
        {
            this.revalidateAfterRender = false;
            await this.RevalidateDependentFields(changedField: null);
        }

        await base.OnAfterRenderAsync(firstRender);
    }

    #endregion

    #region Overrides of MSGComponentBase

    protected override Task ProcessIncomingMessage<T>(ComponentBase? sendingComponent, Event triggeredEvent, T? data) where T : default
    {
        switch (triggeredEvent)
        {
            case Event.CONFIGURATION_CHANGED:
            case Event.PLUGINS_RELOADED:
                this.ApplyOrganizationRules();

                // A choice the organization does not offer anymore shows its error, once the fields hold the new values:
                this.revalidateAfterRender = true;
                this.StateHasChanged();
                break;
        }

        return base.ProcessIncomingMessage(sendingComponent, triggeredEvent, data);
    }

    #endregion

    /// <summary>
    /// What a connection test depends on. A test only counts for the settings it was made with. The
    /// encoding is the one the sign-in uses, cf. MailServerPolicy.GetPasswordEncoding.
    /// </summary>
    private readonly record struct ConnectionSettings(string Host, int Port, MailboxTransportSecurity TransportSecurity, string Username, string Password, MailboxPasswordEncoding PasswordEncoding);

    private ConnectionSettings CurrentSettings => new(this.dataHost.Trim(), this.dataPort, this.dataTransportSecurity, this.dataUsername.Trim(), this.dataPassword, this.PasswordEncoding);

    private ConnectionSettings StoredSettings => new(this.DataSource.Host.Trim(), this.DataSource.Port, this.DataSource.TransportSecurity, this.DataSource.Username.Trim(), this.storedPassword, this.mailServerPolicy.GetPasswordEncoding(this.DataSource));

    /// <summary>
    /// The encoding the next sign-in uses: the one the organization names for the server, if any, and the chosen one otherwise.
    /// </summary>
    private MailboxPasswordEncoding PasswordEncoding => this.mailServerPolicy.GetPasswordEncoding(this.dataHost.Trim(), this.dataPasswordEncoding);

    /// <summary>
    /// Whether the organization names the encoding for the server, so that the user cannot choose another one.
    /// </summary>
    private bool IsPasswordEncodingSetByOrganization => this.mailServerPolicy.GetOrganizationPasswordEncoding(this.dataHost.Trim()) is not null;

    private string PasswordEncodingHelperText => this.IsPasswordEncodingSetByOrganization ? TA("Your organization sets the encoding for this mail server.") : string.Empty;

    /// <summary>
    /// Whether the last test failed because the server refused a username or a password with
    /// characters beyond ASCII, which may be the encoding's fault. Not when the organization names
    /// the encoding: then it is not the user's to choose. Nor on the server of a well-known provider,
    /// also when the user typed its host: there is no IT department to ask, and the server serves
    /// users of every language rather than one region.
    /// </summary>
    private bool ShowsPasswordEncodingHint => this.testedSettings == this.CurrentSettings
        && this.testFailure is MailboxConnectionFailure.AUTHENTICATION_FAILED
        && !this.IsPasswordEncodingSetByOrganization
        && MailboxProviderTemplates.FindByHost(this.dataHost) is null
        && MailboxPasswordEncoding.DependsOnEncoding(this.dataUsername.Trim(), this.dataPassword);

    /// <summary>
    /// The encoding to offer for one more test, cf. MailboxPasswordEncoding.Suggest, or null for none.
    /// </summary>
    private MailboxPasswordEncoding? SuggestedPasswordEncoding => MailboxPasswordEncoding.Suggest(this.osLanguage, this.PasswordEncoding, this.dataUsername.Trim(), this.dataPassword);

    /// <summary>
    /// Whether the settings to connect with are the ones stored for this mailbox.
    /// </summary>
    private bool UsesStoredSettings(ConnectionSettings settings) => this.IsEditing && settings == this.StoredSettings;

    /// <summary>
    /// A new mailbox is only added once a sign-in worked, and an edited one once more when its connection changed.
    /// </summary>
    private bool RequiresConnectionTest => !this.UsesStoredSettings(this.CurrentSettings);

    private bool ConnectionTestSucceeded => this.testedSettings == this.CurrentSettings && this.testFailure is null;

    private bool CanChangeSource => !this.IsEditing || !this.LockSource;

    private bool CanTestConnection => !this.isTestingConnection
        && DataSourceValidation.ValidateMailboxHost(this.dataHost) is null
        && this.dataSourceValidation.ValidatePort(this.dataPort) is null
        && DataSourceValidation.ValidateMailboxTransportSecurity(this.dataTransportSecurity) is null
        && DataSourceValidation.ValidateMailboxUsername(this.dataUsername) is null
        && !string.IsNullOrEmpty(this.dataPassword);

    /// <summary>
    /// The key of the chosen provider, see GetProviderKey, or empty for another provider.
    /// </summary>
    private string SelectedProviderKey => this.selectedOrganizationProvider is { } organizationProvider
        ? GetProviderKey(organizationProvider)
        : this.selectedTemplate is { } template ? GetProviderKey(template) : string.Empty;

    private string SelectedProviderText => this.selectedOrganizationProvider?.Name
        ?? (this.AllowsOnlyOrganizationMailServers ? string.Empty : this.selectedTemplate?.Name ?? T("Another provider"));

    /// <summary>
    /// Whether the organization offers any mail servers of its own.
    /// </summary>
    private bool HasOrganizationProviders => this.organizationProviders.Count > 0;

    /// <summary>
    /// Whether the organization allows mailboxes only on its own mail servers. The user then picks
    /// one of them and enters nothing about the server.
    /// </summary>
    private bool AllowsOnlyOrganizationMailServers => this.mailServerPolicy.AllowsOnlyOrganizationMailServers;

    /// <summary>
    /// Whether the edited mailbox is on a server the organization does not allow.
    /// </summary>
    private bool IsOnServerNotAllowed => this.IsEditing && !this.mailServerPolicy.IsAllowed(this.DataSource.Host);

    /// <summary>
    /// Whether the organization stopped allowing new mailboxes while the dialog was open to add one.
    /// </summary>
    private bool IsAddingNotAllowed => !this.IsEditing && !this.SettingsManager.ConfigurationData.App.AllowUserToAddMailbox;

    private string? ValidateOrganizationProvider(string providerKey) => this.AllowsOnlyOrganizationMailServers && this.organizationProviders.All(provider => GetProviderKey(provider) != providerKey)
        ? TA("Please choose one of the mail servers of your organization.")
        : null;

    /// <summary>
    /// Checks the host, unless it comes from the organization: then the choice of its mail server is
    /// checked instead, and nobody is told about a host they cannot enter.
    /// </summary>
    private string? ValidateHost(string host) => this.AllowsOnlyOrganizationMailServers ? null : DataSourceValidation.ValidateMailboxHost(host);

    /// <summary>
    /// Whether AI Studio fills in the server settings, from a mail server of the organization or
    /// from a public template which knows the host. They are hidden then, until the user asks for them.
    /// </summary>
    private bool AreServerSettingsFilledIn => this.AllowsOnlyOrganizationMailServers || this.selectedOrganizationProvider is not null || this.selectedTemplate is { Host.Length: > 0 };

    private bool AreServerDetailsShown => !this.AreServerSettingsFilledIn || this.showServerDetails;

    // While the details are hidden, the button stands in for the whole server section and keeps its distance:
    private string ServerDetailsButtonClass => this.showServerDetails ? "mb-3" : "mb-6";

    private void ToggleServerDetails() => this.showServerDetails = !this.showServerDetails;

    private string SignInGroupClass => this.authFailure is null
        ? "border-dashed border rounded-lg pa-3 mb-6"
        : "border-dashed border-2 mud-border-error rounded-lg pa-3 mb-6";

    private string AuthFailureText => this.authFailure is null
        ? string.Empty
        : string.Format(TA("Signing in to this mailbox failed on {0}. Presumably your password changed. AI Studio does not try again on its own, so that your account is not locked. Enter your new password below and save it, or test the connection."), this.authFailure.FailedAtUtc.ToLocalTime().ToString("g", I18N.I.Culture));

    private string RootFolderText => string.IsNullOrEmpty(this.dataRootFolder) ? T("Whole mailbox") : this.dataRootFolder;

    // Without a root folder, the sent mails and the drafts belong to the whole mailbox anyway:
    private bool HasRootFolder => !string.IsNullOrEmpty(this.dataRootFolder);

    private string AIStudioDeletionFolderText => string.Format(T("Folder of AI Studio: {0}"), MailDeletionFolder.DEFAULT_NAME);

    private string DeletionFolderText => string.IsNullOrEmpty(this.dataDeletionFolder) ? this.AIStudioDeletionFolderText : this.dataDeletionFolder;

    /// <summary>
    /// Whether the folder AI Studio creates on its own would be of no use on this server, cf. MailDeletionFolder.NeedsChoice.
    /// </summary>
    private bool NeedsDeletionFolder => MailDeletionFolder.NeedsChoice(this.serverFolders);

    private string NoDeletionFolderText => this.NeedsDeletionFolder ? T("No folder selected yet") : this.AIStudioDeletionFolderText;

    /// <summary>
    /// What the settings say about the account, with what the user entered here so far.
    /// </summary>
    private MailAccount Account => this.SettingsManager.GetMailAccount(this.CreateDataSource());

    /// <summary>
    /// Whether AI Studio could index a folder. One which takes deleted mails stays out of every index of the account.
    /// </summary>
    private Func<MailServerFolder, bool> RootFolderRule
    {
        get
        {
            var deletionFolders = MailDeletionFolder.FindAll(this.serverFolders, this.Account.DeletionFolders).ToList();
            return folder => MailFolderPicker.CanBeSelected(folder, this.serverFolders) && !MailFolderSelection.IsWithin(folder, deletionFolders);
        }
    }

    private Func<MailServerFolder, bool> DeletionFolderRule
    {
        get
        {
            var account = this.Account;
            return folder => MailDeletionFolder.IsSuitable(folder, this.serverFolders, account);
        }
    }

    /// <summary>
    /// Why the AI cannot delete mails with the current choice, or empty. Nothing else depends on it, so the mailbox can be saved all the same.
    /// </summary>
    private string DeletionFolderIssue
    {
        get
        {
            if (!this.ConnectionTestSucceeded)
                return string.Empty;

            if (string.IsNullOrEmpty(this.dataDeletionFolder))
                return this.NeedsDeletionFolder
                    ? TA("Your mail server has a folder which shows all mails. A deleted mail would still turn up there, and the AI would find it again, unless it lies in the trash. So the AI cannot delete mails until you select the trash here. Mind that your mail server may empty the trash on its own after some time.")
                    : string.Empty;

            if (MailDeletionFolder.Find(this.serverFolders, this.dataDeletionFolder) is not { } folder)
                return string.Format(TA("The selected folder '{0}' is no longer there. Please select another one. Until then, the AI cannot delete mails."), this.dataDeletionFolder);

            return this.DeletionFolderRule(folder)
                ? string.Empty
                : string.Format(TA("The selected folder '{0}' cannot take the deleted mails, e.g., because AI Studio indexes it. Please select another one. Until then, the AI cannot delete mails."), this.dataDeletionFolder);
        }
    }

    private string ConfidenceLevelText => this.dataConfidenceLevel is ConfidenceLevel.NONE ? string.Empty : this.dataConfidenceLevel.Name;

    private OutboundDataRestriction MinimumOutboundDataRestriction => this.SettingsManager.ConfigurationData.MailboxSettings.MinimumOutboundDataRestriction;

    private string TestResultText
    {
        get
        {
            if (this.isTestingConnection)
                return T("Testing the connection ...");

            if (this.testedSettings != this.CurrentSettings)
                return this.RequiresConnectionTest ? T("Not tested yet.") : string.Empty;

            return this.testFailure is { } failure ? failure.Description : T("Connection successful.");
        }
    }

    private Color TestResultColor => this.testedSettings != this.CurrentSettings
        ? Color.Default
        : this.testFailure is null ? Color.Success : Color.Error;

    private string TestResultIcon => this.testedSettings != this.CurrentSettings
        ? AppIcons.PENDING
        : this.testFailure is null ? AppIcons.SUCCESS : AppIcons.ERROR;

    private EmbeddingProvider? SelectedEmbedding => this.SettingsManager.ConfigurationData.EmbeddingProviders
        .FirstOrDefault(x => x.Id == this.dataEmbeddingId);

    private bool SelectedCloudEmbedding => this.SelectedEmbedding is { IsSelfHosted: false };

    private int ProviderMaxChunkTokenLength => this.SelectedEmbedding?.EffectiveTokenLimit ?? EmbeddingProvider.DEFAULT_TOKEN_LIMIT;

    private string MaxChunkTokenLengthHelperText => string.Format(
        T("Maximum number of tokens per chunk for this data source. The embedding provider default is {0} tokens."),
        this.ProviderMaxChunkTokenLength);

    private string ChunkOverlapTokenLengthHelperText => string.Format(
        T("Number of tokens repeated at the start of the next chunk. The default overlap is {0} tokens."),
        DataSourceEmbeddingService.DEFAULT_CHUNK_OVERLAP_TOKEN_LENGTH);

    private DataSourceMailbox CreateDataSource() => new()
    {
        Id = this.dataId,
        Num = this.dataNum,
        Name = this.dataName,
        Type = DataSourceType.MAILBOX,
        EmbeddingId = this.dataEmbeddingId,
        MaxChunkTokenLength = this.dataMaxChunkTokenLength,
        ChunkOverlapTokenLength = this.dataChunkOverlapTokenLength,
        ConfidenceLevel = this.dataConfidenceLevel,

        // Kept out of reach of the form while the source is locked, so a stale field cannot point an
        // indexed mailbox somewhere else:
        Host = this.CanChangeSource ? this.dataHost.Trim() : this.DataSource.Host,
        Username = this.CanChangeSource ? this.dataUsername.Trim() : this.DataSource.Username,
        RootFolder = this.CanChangeSource ? this.dataRootFolder : this.DataSource.RootFolder,

        IncludeSentAndDrafts = this.dataIncludeSentAndDrafts,
        DeletionFolder = this.dataDeletionFolder,
        Port = this.dataPort,
        TransportSecurity = this.dataTransportSecurity,
        AuthMethod = MailboxAuthMethod.PASSWORD,
        PasswordEncoding = this.dataPasswordEncoding,
        MaxAge = this.dataMaxAge,
        IndexAttachments = this.dataIndexAttachments,
        MaxAttachmentSizeMegabytes = this.dataMaxAttachmentSizeMegabytes,
        OutboundDataRestriction = this.dataOutboundDataRestriction,
        MaxMatches = this.dataMaxMatches,
        UpdatesPausedSinceUtc = this.dataUpdatesPausedSinceUtc,
    };

    //
    // A key per choice rather than the name: an organization may well call its mail server like
    // one of the well-known providers, e.g., "Microsoft Exchange Server".
    //
    private static string GetProviderKey(DataMailboxProvider organizationProvider) => $"organization:{organizationProvider.Id}";

    private static string GetProviderKey(MailboxProviderTemplate template) => $"template:{template.Name}";

    /// <summary>
    /// Reads what the organization decides about mailboxes and fits the dialog to it.
    /// </summary>
    /// <remarks>
    /// Runs when the dialog opens and again whenever a configuration plugin changes while it is
    /// open. Either way, the dialog offers what it would offer when opened anew, and keeps what the
    /// user entered as far as the organization allows it.
    /// </remarks>
    private void ApplyOrganizationRules()
    {
        // The mail servers of the organization come from the running configuration plugins:
        this.organizationProviders = PluginFactory.GetMailboxProviders();
        this.mailServerPolicy = MailServerPolicy.Read(this.SettingsManager);
        this.FitProviderSelection();

        // A level the organization ruled out is not offered anymore, so the dialog switches to the
        // one which applies anyway, see MailToolResults.GetRequirements:
        this.dataOutboundDataRestriction = this.dataOutboundDataRestriction.StricterOf(this.MinimumOutboundDataRestriction);
    }

    /// <summary>
    /// Fits the chosen provider to the mail servers the organization offers right now.
    /// </summary>
    private void FitProviderSelection()
    {
        //
        // While the source can be changed, a chosen mail server of the organization is followed by
        // its id: when the organization changed how to reach it, its new settings apply. A locked
        // source keeps its host, so only the host tells which server of the organization it is on:
        //
        if (this.selectedOrganizationProvider is { } chosenOrganizationProvider && this.CanChangeSource)
        {
            var currentOrganizationProvider = this.organizationProviders.FirstOrDefault(provider => provider.Id == chosenOrganizationProvider.Id);
            if (currentOrganizationProvider is not null && (currentOrganizationProvider.Host != chosenOrganizationProvider.Host || currentOrganizationProvider.Port != chosenOrganizationProvider.Port || currentOrganizationProvider.TransportSecurity != chosenOrganizationProvider.TransportSecurity))
                this.SelectProvider(GetProviderKey(currentOrganizationProvider));
            else
                this.selectedOrganizationProvider = currentOrganizationProvider;
        }
        else
            this.selectedOrganizationProvider = null;

        this.selectedOrganizationProvider ??= this.organizationProviders.FirstOrDefault(provider => MailServerHosts.AreSame(provider.Host, this.dataHost));

        // The mail servers of the organization go before the public templates, which are not offered
        // at all while the organization allows its own mail servers only:
        if (this.selectedOrganizationProvider is not null || this.AllowsOnlyOrganizationMailServers)
            this.selectedTemplate = null;

        // A new mailbox with a single mail server to choose from has nothing to choose:
        if (!this.IsEditing && this.AllowsOnlyOrganizationMailServers && this.selectedOrganizationProvider is null && this.organizationProviders.Count == 1)
            this.SelectProvider(GetProviderKey(this.organizationProviders[0]));
    }

    private void SelectProvider(string? providerKey)
    {
        this.selectedOrganizationProvider = this.organizationProviders.FirstOrDefault(candidate => GetProviderKey(candidate) == providerKey);
        this.selectedTemplate = MailboxProviderTemplates.ALL.FirstOrDefault(candidate => GetProviderKey(candidate) == providerKey);
        if (this.selectedOrganizationProvider is { } organizationProvider)
        {
            this.dataHost = organizationProvider.Host;
            this.dataPort = organizationProvider.Port;
            this.dataTransportSecurity = organizationProvider.TransportSecurity;
        }
        else if (this.selectedTemplate is { } template)
        {
            this.dataHost = template.Host;
            this.dataPort = template.Port;
            this.dataTransportSecurity = template.TransportSecurity;
        }
    }

    private void SelectTransportSecurity(MailboxTransportSecurity transportSecurity)
    {
        //
        // Who switches the encryption usually means the port that comes with it, unless they
        // entered a port of their own:
        //
        if (this.dataPort == this.dataTransportSecurity.UsualPort && transportSecurity.UsualPort is { } usualPort)
            this.dataPort = usualPort;

        this.dataTransportSecurity = transportSecurity;
    }

    private void SelectPasswordEncoding(MailboxPasswordEncoding passwordEncoding) => this.dataPasswordEncoding = passwordEncoding;

    /// <summary>
    /// Tests the connection once more, in the encoding SuggestedPasswordEncoding offers. Like every
    /// test, it is exactly one sign-in, and only the user starts it.
    /// </summary>
    private async Task TestWithSuggestedPasswordEncoding()
    {
        if (this.SuggestedPasswordEncoding is not { } suggestedPasswordEncoding)
            return;

        this.dataPasswordEncoding = suggestedPasswordEncoding;
        await this.TestConnection();
    }

    private async Task TestConnection()
    {
        if (!this.CanTestConnection)
            return;

        var settings = this.CurrentSettings;
        var serverAnswer = string.Empty;
        this.isTestingConnection = true;
        this.folderIssue = string.Empty;
        this.newDeletionFolderIssue = string.Empty;

        try
        {
            var mailbox = this.CreateDataSource();
            var policy = MailServerPolicy.Read(this.SettingsManager);
            using var timeout = new CancellationTokenSource(CONNECTION_TEST_TIMEOUT);
            this.CapabilitiesLog.Repeat(mailbox.Id);
            await using var connector = new ImapMailboxConnector(this.CapabilitiesLog);
            await connector.ConnectAsync(mailbox, settings.Password, policy, timeout.Token);
            this.dataPasswordEncoding = policy.GetPasswordEncoding(mailbox);
            this.serverFolders = await connector.GetFoldersAsync(false, timeout.Token);
            this.testFailure = null;
            this.Logger.LogInformation($"Tested the connection of the mailbox '{this.dataId}' successfully.");
        }
        catch (MailboxConnectionException e)
        {
            this.serverFolders = [];
            this.testFailure = e.Failure;
            serverAnswer = e.InnerException?.Message ?? string.Empty;
            this.Logger.LogWarning($"Testing the connection of the mailbox '{this.dataId}' failed: {e.Failure} ({e.InnerException?.GetType().Name ?? "no inner exception"}).");
        }
        catch (OperationCanceledException)
        {
            this.serverFolders = [];
            this.testFailure = MailboxConnectionFailure.NETWORK_UNAVAILABLE;
            this.Logger.LogWarning($"Testing the connection of the mailbox '{this.dataId}' took too long.");
        }
        finally
        {
            this.testedSettings = settings;
            this.isTestingConnection = false;
        }

        await this.RecordSignInOutcomeAsync(settings, this.testFailure, serverAnswer);
        await this.form.ValidateAsync();
    }

    private Task<MailServerFolder?> CreateRootFolder(string parentFullName, string name) => this.CreateFolder(parentFullName, name, issue => this.folderIssue = issue);

    private Task<MailServerFolder?> CreateDeletionFolder(string parentFullName, string name) => this.CreateFolder(parentFullName, name, issue => this.newDeletionFolderIssue = issue);

    /// <summary>
    /// Creates a folder on the server.
    /// </summary>
    /// <param name="parentFullName">The full name of the folder to create it in, or empty for the top level.</param>
    /// <param name="name">The name of the new folder.</param>
    /// <param name="showIssue">Shows why the folder was not created, next to where the user asked for it. Empty for no issue.</param>
    /// <returns>The folder, or null when the server did not create it.</returns>
    private async Task<MailServerFolder?> CreateFolder(string parentFullName, string name, Action<string> showIssue)
    {
        var settings = this.CurrentSettings;
        var serverAnswer = string.Empty;
        showIssue(string.Empty);

        MailboxConnectionFailure? failure = null;
        try
        {
            using var timeout = new CancellationTokenSource(CONNECTION_TEST_TIMEOUT);
            await using var connector = new ImapMailboxConnector(this.CapabilitiesLog);
            await connector.ConnectAsync(this.CreateDataSource(), settings.Password, MailServerPolicy.Read(this.SettingsManager), timeout.Token);
            var createdFolder = await connector.CreateFolderAsync(parentFullName, name, timeout.Token);

            this.serverFolders = [..this.serverFolders, createdFolder];
            this.Logger.LogInformation($"Created a folder in the mailbox '{this.dataId}'.");
            return createdFolder;
        }
        catch (MailboxConnectionException e)
        {
            failure = e.Failure;
            serverAnswer = e.InnerException?.Message ?? string.Empty;
            showIssue(e.Failure is MailboxConnectionFailure.SERVER_ERROR
                ? T("The server did not create the folder. Perhaps a folder of this name exists already.")
                : e.Failure.Description);

            this.Logger.LogWarning($"Creating a folder in the mailbox '{this.dataId}' failed: {e.Failure} ({e.InnerException?.GetType().Name ?? "no inner exception"}).");
            return null;
        }
        catch (ArgumentException)
        {
            showIssue(T("This name is too long, or it contains a character the server reserves for folder paths."));
            return null;
        }
        catch (OperationCanceledException)
        {
            showIssue(MailboxConnectionFailure.NETWORK_UNAVAILABLE.Description);
            return null;
        }
        finally
        {
            if (failure is MailboxConnectionFailure.AUTHENTICATION_FAILED)
                await this.RecordSignInOutcomeAsync(settings, failure, serverAnswer);
        }
    }

    /// <summary>
    /// Records what a sign-in with the stored settings showed, cf. the remarks of this dialog.
    /// </summary>
    /// <param name="settings">The settings the sign-in used.</param>
    /// <param name="failure">Why the sign-in failed, or null when it worked.</param>
    /// <param name="serverAnswer">What the server answered to a failed sign-in, which often says why, e.g., that it requires an app password.</param>
    private async Task RecordSignInOutcomeAsync(ConnectionSettings settings, MailboxConnectionFailure? failure, string serverAnswer)
    {
        if (!this.UsesStoredSettings(settings))
            return;

        var indexStore = await this.DatabaseClientProvider.GetIndexStoreAsync();
        switch (failure)
        {
            case null:
                await indexStore.ClearMailboxAuthFailureAsync(this.dataId, CancellationToken.None);
                this.authFailure = null;
                break;

            case MailboxConnectionFailure.AUTHENTICATION_FAILED:
                this.authFailure = MailboxAuthFailure.FromServerAnswer(serverAnswer);
                await indexStore.UpsertMailboxAuthFailureAsync(this.dataId, this.authFailure, CancellationToken.None);
                break;
        }
    }

    private async Task Store()
    {
        if (this.IsAddingNotAllowed)
            return;

        await this.form.ValidateAsync();

        if (this.RequiresConnectionTest && this.dataSourceValidation.ValidateTestedConnection() is { } testIssue)
        {
            Array.Resize(ref this.dataIssues, this.dataIssues.Length + 1);
            this.dataIssues[^1] = testIssue;
            this.dataIsValid = false;
        }

        this.dataSecretStorageIssue = string.Empty;

        // When the data is not valid, we don't store it:
        if (!this.dataIsValid)
            return;

        var mailbox = this.CreateDataSource();

        //
        // Only when editing: while adding, DataSource is still default, and nothing has been
        // prepared for a mailbox which does not exist yet.
        //
        if (this.IsEditing && !await DataSourceReindexWarning.ConfirmDataSourceChangeAsync(this.DialogService, this.SettingsManager, this.DataSourceEmbeddingService, this.DataSource, mailbox))
            return;

        //
        // The OS keyring stores the password under the name of the mailbox, so a renamed mailbox
        // gets a new entry, and the old one goes once the new one is in place:
        //
        var isRenamed = this.IsEditing && !string.Equals(this.DataSource.Name, mailbox.Name, StringComparison.Ordinal);
        var isNewPassword = !this.IsEditing || !string.Equals(this.dataPassword, this.storedPassword, StringComparison.Ordinal);
        if (isNewPassword || isRenamed)
        {
            var storeResponse = await this.RustService.SetSecret(mailbox, this.dataPassword, SecretStoreType.DATA_SOURCE);
            if (!storeResponse.Success)
            {
                this.dataSecretStorageIssue = string.Format(TA("Failed to store the password in the operating system. The message was: {0}. Please try again."), storeResponse.Issue);
                await this.form.ValidateAsync();
                return;
            }
        }

        //
        // A name which differs only in case keeps the old entry: some keyrings ignore case, so both
        // names lead to the same entry, and deleting the old one would delete the password:
        //
        if (isRenamed && !string.Equals(this.DataSource.Name, mailbox.Name, StringComparison.OrdinalIgnoreCase))
        {
            var deleteResponse = await this.RustService.DeleteSecret(this.DataSource, SecretStoreType.DATA_SOURCE);
            if (!deleteResponse.Success)
                this.Logger.LogWarning($"Failed to delete the password of the mailbox '{this.dataId}' stored under its previous name: {deleteResponse.Issue}");
        }

        // A new password, or the encoding of a successful connection test, earns the next synchronization one attempt to sign in:
        var isNewPasswordEncoding = this.IsEditing && this.DataSource.PasswordEncoding != mailbox.PasswordEncoding;
        if (this.IsEditing && (isNewPassword || isNewPasswordEncoding))
        {
            var indexStore = await this.DatabaseClientProvider.GetIndexStoreAsync();
            await indexStore.ClearMailboxAuthFailureAsync(this.dataId, CancellationToken.None);
        }

        this.MudDialog.Close(DialogResult.Ok(mailbox));
    }

    private void Cancel() => this.MudDialog.Cancel();

    /// <summary>
    /// Gives the fields which are checked against each other a fresh verdict: the embedding provider
    /// and the required confidence level, and the token limits, which depend on the embedding provider.
    /// The provider joins them, because its rule reads what the organization allows.
    /// </summary>
    private Task RevalidateDependentFields(IFormComponent? changedField) => DependentFieldValidation.RevalidateAsync(changedField, this.providerSelect, this.embeddingSelect, this.confidenceLevelSelect, this.maxChunkTokenLengthField, this.chunkOverlapTokenLengthField);

    private Task RevalidateAfterFieldChange(FormFieldChangedEventArgs change) => this.RevalidateDependentFields(change.Field);

    private string? ValidateMaxChunkTokenLength(int maxChunkTokenLength)
    {
        if (!this.showExpertSettings)
            return null;

        if (maxChunkTokenLength < 1)
            return TA("Please enter a token limit of at least 1.");

        var providerMaxChunkTokenLength = this.ProviderMaxChunkTokenLength;
        if (maxChunkTokenLength > providerMaxChunkTokenLength)
            return string.Format(T("The data source token limit must not be larger than the embedding provider token limit ({0})."), providerMaxChunkTokenLength);

        return null;
    }

    private string? ValidateChunkOverlapTokenLength(int chunkOverlapTokenLength)
    {
        if (!this.showExpertSettings)
            return null;

        if (chunkOverlapTokenLength < 0)
            return TA("Please enter 0 or a positive overlap length.");

        var effectiveMaxChunkTokenLength = this.dataMaxChunkTokenLength > 0
            ? this.dataMaxChunkTokenLength
            : this.ProviderMaxChunkTokenLength;
        if (chunkOverlapTokenLength >= effectiveMaxChunkTokenLength)
            return T("The overlap must be smaller than the effective token limit.");

        return null;
    }

    private void ToggleExpertSettings()
    {
        this.showExpertSettings = !this.showExpertSettings;
        if (this.showExpertSettings && this.dataMaxChunkTokenLength < 1)
            this.dataMaxChunkTokenLength = this.ProviderMaxChunkTokenLength;

        // The token limits are only checked while they are shown. The field learns the limit set
        // above only with the next render, so it is checked after that:
        this.revalidateAfterRender = true;
    }

    /// <summary>
    /// Selects the embedding provider the user just added from within this dialog, so that what they
    /// entered so far, the password and the tested connection included, can be saved right away.
    /// </summary>
    /// <remarks>
    /// Only when no existing provider is selected, which includes the provider of a mailbox that was
    /// deleted since. Like the token limit in ToggleExpertSettings, the field learns its new value only
    /// with the next render, so it is checked after that.
    /// </remarks>
    private void SelectAddedEmbeddingProvider(EmbeddingProvider provider)
    {
        if (this.SelectedEmbedding is null)
            this.dataEmbeddingId = provider.Id;

        this.revalidateAfterRender = true;
    }

    private string GetExpertStyles => this.showExpertSettings ? "border-2 border-dashed rounded pa-2" : string.Empty;
}