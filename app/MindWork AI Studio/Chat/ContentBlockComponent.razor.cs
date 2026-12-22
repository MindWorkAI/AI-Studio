using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using AIStudio.Components;
using AIStudio.Dialogs;
using AIStudio.Provider;
using AIStudio.Settings;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using AIStudio.Tools.ToolCallingSystem.Harness;
using Microsoft.AspNetCore.Components;

namespace AIStudio.Chat;

/// <summary>
/// The UI component for a chat content block, i.e., for any IContent.
/// </summary>
public partial class ContentBlockComponent : MSGComponentBase
{
    private const string CHAT_MATH_SYNC_FUNCTION = "chatMath.syncContainer";
    private const string CHAT_MATH_DISPOSE_FUNCTION = "chatMath.disposeContainer";
    private const string WATCH_CLAMP_FUNCTION = "watchClamp";
    private const string REMEMBER_MESSAGE_ANCHOR_FUNCTION = "rememberMessageAnchor";
    private const string RESTORE_CHAT_ANCHOR_FUNCTION = "restoreChatAnchor";

    /// <summary>
    /// How many files of an answer the export menu lists one by one; beyond that, it groups them by kind.
    /// </summary>
    private const int MAX_FILES_WITHOUT_SUBMENUS = 5;

    /// <summary>
    /// How long a step of thinking takes at least, as its line says: one which arrived in a single piece
    /// took no time at all, and "Thought for 0 s" would read as if it never happened.
    /// </summary>
    private static readonly TimeSpan MIN_THINKING_DURATION = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How many characters of what a tool call was used for its row shows, see ToolCallPurpose.
    /// </summary>
    private const int MAX_TOOL_CALL_PURPOSE_LENGTH = 80;

    /// <summary>
    /// The role of the chat content block.
    /// </summary>
    [Parameter]
    public ChatRole Role { get; init; } = ChatRole.NONE;

    /// <summary>
    /// The content.
    /// </summary>
    [Parameter]
    public IContent Content { get; init; } = new ContentText();
    
    /// <summary>
    /// The content type.
    /// </summary>
    [Parameter]
    public ContentType Type { get; init; } = ContentType.NONE;
    
    /// <summary>
    /// When was the content created?
    /// </summary>
    [Parameter]
    public DateTimeOffset Time { get; init; }
    
    /// <summary>
    /// Optional CSS classes.
    /// </summary>
    [Parameter]
    public string Class { get; set; } = string.Empty;
    
    [Parameter]
    public bool IsLastContentBlock { get; set; }

    /// <summary>
    /// Whether the actions below the message show only under the pointer, or while the keyboard or its
    /// menu is in them. The chat shows those of its last message all the time, and those of every other
    /// message this way, so that a long chat stays calm. Their row keeps its room either way, so nothing
    /// moves when they show up.
    /// </summary>
    [Parameter]
    public bool AreActionsOnHoverOnly { get; set; }

    /// <summary>
    /// Whether the message shows as in a chat: a prompt in a tinted bubble on the right, with its actions
    /// below it on the right, and any other message on the page without a frame. Assistants keep the
    /// card, which sets their result apart from their fields.
    /// </summary>
    [Parameter]
    public bool UsesChatLayout { get; set; }

    /// <summary>
    /// Whether the message in a chat clamps after four lines, see ContentBlockComponent.razor. Null leaves
    /// it to the message: a prompt clamps from the start, an answer stays open. The chat keeps this in
    /// memory only, so a chat opens as if it were new.
    /// </summary>
    [Parameter]
    public bool? IsClamped { get; set; }

    /// <summary>
    /// Tells the chat when Show more or Show less clamps or opens the message, so that Collapse all
    /// and Expand all know which messages are clamped.
    /// </summary>
    [Parameter]
    public EventCallback<bool> IsClampedChanged { get; set; }

    [Parameter]
    public bool IsSecondToLastBlock { get; set; }

    [Parameter]
    public Func<IContent, Task>? RemoveBlockFunc { get; set; }

    /// <summary>
    /// Takes the given attachments away from the message, after the user removed them in its attachments dialog.
    /// </summary>
    /// <remarks>
    /// Removing needs whoever keeps the message: the chat stores itself without the attachments, or else they would
    /// come back when the chat is opened again, and only then deletes the files of its managed attachments. Without
    /// it, the dialog only shows the attachments.
    /// </remarks>
    [Parameter]
    public Func<IContent, IReadOnlyList<FileAttachment>, Task>? RemoveAttachmentsFunc { get; set; }
    
    [Parameter]
    public Func<IContent, Task>? RegenerateFunc { get; set; }

    [Parameter]
    public Func<IContent, Task>? RollbackFunc { get; set; }

    /// <summary>
    /// Continues the chat in a copy which holds it up to this message. Null leaves it out of the menu, e.g.,
    /// for a chat which is not stored.
    /// </summary>
    [Parameter]
    public Func<IContent, Task>? ContinueInCopyFunc { get; set; }

    /// <summary>
    /// Whether the copy can be made right now. It waits, e.g., while an answer is being written.
    /// </summary>
    [Parameter]
    public Func<bool> IsContinueInCopyEnabled { get; set; } = () => false;
    
    [Parameter]
    public Func<IContent, Task>? EditLastBlockFunc { get; set; }
    
    [Parameter]
    public Func<IContent, Task>? EditLastUserBlockFunc { get; set; }
    
    [Parameter]
    public Func<bool> RegenerateEnabled { get; set; } = () => false;

    /// <summary>
    /// Whether the user may change the messages of the chat right now, i.e., remove, edit, regenerate, or roll back.
    /// </summary>
    /// <remarks>
    /// The chat answers false while an answer is being written for it, since every change to a message
    /// would collide with the answer. Whoever passes none of these actions needs no answer here.
    /// </remarks>
    [Parameter]
    public Func<bool> BlockActionsEnabled { get; set; } = () => false;

    /// <summary>
    /// What the export offers, used both as the label of the export button and as the title of
    /// the save dialog.
    /// </summary>
    /// <remarks>
    /// Only AI blocks offer the export menu, so this always names something the AI produced. In the
    /// chat that is its response, whereas in an assistant it is the result, and there the user sees
    /// no chat at all. Whoever renders this block knows which of the two it is. Null falls back to
    /// the chat wording. A code block of a message of the user is saved with the label of its
    /// button as the title instead.
    /// </remarks>
    [Parameter]
    public string? ExportTitle { get; set; }

    /// <summary>
    /// What an export of this block is named after, which the save dialog suggests as file name.
    /// </summary>
    /// <remarks>
    /// In the chat that is the name of the chat, in an assistant whatever the assistant says its
    /// result is about. Whoever renders this block knows which of the two it is. A table or a code
    /// block with a heading above it is named after that heading instead. Null falls back to a
    /// generic name.
    /// </remarks>
    [Parameter]
    public string? ExportFileName { get; set; }

    /// <summary>
    /// Whether copying or exporting an AI answer of this block ends it with the notice that AI
    /// generated it, when that is switched on.
    /// </summary>
    /// <remarks>
    /// An assistant whose answer is meant for another model rather than for a reader, such as the
    /// prompt optimizer, turns this off, the same way as for its "Copy result" button.
    /// </remarks>
    [Parameter]
    public bool AddsAIGeneratedContentDisclosure { get; set; } = true;

    /// <summary>
    /// Sends the text of this block to the given assistant, or into a new chat.
    /// </summary>
    /// <remarks>
    /// Null hides the menu for it. An assistant shows its result with this block as well, and it offers
    /// sending the result through its own footer instead.
    /// </remarks>
    [Parameter]
    public Func<IContent, Tools.Components, Task>? SendToFunc { get; set; }

    /// <summary>
    /// The assistants and the chat the menu offers, in its order, see AssistantLaunchService.GetDestinationsFor.
    /// </summary>
    /// <remarks>
    /// Whoever passes SendToFunc passes them as well, so that a chat asks for them once for all of its blocks.
    /// </remarks>
    [Parameter]
    public IReadOnlyList<Tools.Components> SendToDestinations { get; set; } = [];

    /// <summary>
    /// Tells where the content of this block comes from, so that an export into a Word template lets the AI task fill
    /// the template, see DocumentExportSource.
    /// </summary>
    /// <remarks>
    /// Asked at the time of the export, since the restrictions of a chat grow with it. Null for a block whose source
    /// nobody knows: its export writes the content in place of the sample text of the template, without sending it
    /// anywhere.
    /// </remarks>
    [Parameter]
    public Func<DocumentExportSource>? ExportSourceFunc { get; set; }

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private RustService RustService { get; init; } = null!;

    [Inject]
    private AIGeneratedContentDisclosureService DisclosureService { get; init; } = null!;

    [Inject]
    private IJSRuntime JsRuntime { get; init; } = null!;

    [Inject]
    private ILogger<ContentBlockComponent> Logger { get; init; } = null!;

    [Inject]
    private PandocAvailabilityService PandocAvailability { get; init; } = null!;

    [Inject]
    private ToolRegistry ToolRegistry { get; init; } = null!;

    [Inject]
    private DocumentTemplateFillingService DocumentTemplateFilling { get; init; } = null!;

    [Inject]
    private PromptInjectionGuardService PromptInjectionGuard { get; init; } = null!;

    private bool HideContent { get; set; }
    private bool hasRenderHash;
    private int lastRenderHash;
    private string cachedMarkdownRenderPlanInput = string.Empty;
    private MarkdownRenderPlan cachedMarkdownRenderPlan = MarkdownRenderPlan.EMPTY;
    private string cachedMessageFilesInput = string.Empty;
    private IReadOnlyList<MessageFile> cachedMessageFiles = [];
    private char csvSeparator = ',';
    private ElementReference mathContentContainer;
    private string lastMathRenderSignature = string.Empty;
    private bool hasActiveMathContainer;
    private bool isDisposed;
    private bool isMenuOpen;
    private bool isClamped;
    private bool hasClampState;
    private bool? lastIsClampedParameter;
    private ElementReference clampElement;
    private ElementReference blockElement;
    private ElementReference actionsElement;
    private string watchedClampElementId = string.Empty;
    private bool mustRestoreAnchorAfterRender;
    private readonly HashSet<int> expandedToolInvocations = [];

    /// <summary>
    /// Whether this block can be exported.
    /// </summary>
    /// <remarks>
    /// We wait for the stream to finish: half an answer is nothing anybody wants in a document,
    /// and waiting keeps us from searching for a text which still grows with every token. Only text
    /// can be completely exported; an image, for example, has no representation our formats could write.
    /// </remarks>
    private bool CanExport => !this.IsBeingWritten && this.Content.TryGetMarkdownText(out _);

    /// <summary>
    /// Whether this block offers its answer for export through the export menu: entirely, and file by file.
    /// </summary>
    private bool CanExportAnswer => this.Role is ChatRole.AI && this.CanExport;

    /// <summary>
    /// Whether each code block of this block can be saved on its own, through a button at the block.
    /// </summary>
    /// <remarks>
    /// Besides an answer, this holds for a message of the user: code the user sent weeks ago can be
    /// got back that way after many changes to it, without copying it out of the chat.
    /// </remarks>
    private bool CanSaveCodeBlocks => this.Role is ChatRole.AI or ChatRole.USER && this.CanExport;

    /// <summary>
    /// Whether this block offers its text to an assistant or a new chat.
    /// </summary>
    private bool CanSendTo => this.SendToFunc is not null && this.SendToDestinations.Count > 0 && this.Role is ChatRole.AI or ChatRole.USER && this.Content is ContentText;

    /// <summary>
    /// Whether the message has something to copy: not, e.g., an answer which stopped before the model wrote
    /// a word, which only says why.
    /// </summary>
    private bool IsCopyOffered => this.Content is not ContentText text || !string.IsNullOrWhiteSpace(text.Text);

    /// <summary>
    /// Whether the text of this block can be sent right now.
    /// </summary>
    /// <remarks>
    /// Like the export, the menu waits for the stream to finish: half an answer is nothing anybody wants
    /// to continue with. Sending changes nothing in this chat, so an answer written meanwhile for another
    /// block does not stand in the way.
    /// </remarks>
    private bool IsSendToEnabled => !this.IsBeingWritten && this.Content is ContentText text && !string.IsNullOrWhiteSpace(text.Text);

    /// <summary>
    /// Whether this block leaves AI Studio with the notice that AI generated it, when that is switched on.
    /// </summary>
    private bool GetsAIGeneratedContentDisclosure => this.Role is ChatRole.AI && this.AddsAIGeneratedContentDisclosure;

    /// <summary>
    /// Whether the menu of this block offers to roll the chat back to it: an answer which is not the last one.
    /// The last answer offers to regenerate itself instead.
    /// </summary>
    private bool IsRollbackOffered => !this.IsLastContentBlock && this.Role is ChatRole.AI && this.RollbackFunc is not null;

    /// <summary>
    /// Whether the menu of this block offers to continue the chat in a copy which ends with it: every prompt
    /// and every answer. Right above it, an older answer offers to continue from it in place, see
    /// <see cref="this.IsRollbackOffered"/>, so that the two read as a pair.
    /// </summary>
    private bool IsContinueInCopyOffered => this.ContinueInCopyFunc is not null && this.Role is ChatRole.AI or ChatRole.USER && this.Content is ContentText;

    /// <summary>
    /// Whether this block offers to edit it: the last prompt of the chat, with its answer after it or,
    /// when that answer is missing, as the last block, see <see cref="this.EditPromptAsync"/>.
    /// </summary>
    private bool IsEditOffered => this.Role is ChatRole.USER
                                  && ((this.IsSecondToLastBlock && this.EditLastUserBlockFunc is not null)
                                      || (this.IsLastContentBlock && this.EditLastBlockFunc is not null));

    /// <summary>
    /// Puts the last prompt back into the composer to edit it. A prompt with an answer after it loses
    /// that answer as well, since the edited prompt will get a new one; a prompt without an answer, e.g.,
    /// after the answer failed, simply goes back.
    /// </summary>
    private Task EditPromptAsync() => this.IsLastContentBlock ? this.EditLastBlock() : this.EditLastUserBlock();

    /// <summary>
    /// Whether the menu below this block has any entry, see ContentBlockComponent.razor.
    /// </summary>
    private bool HasMessageMenu => this.CanExportAnswer || this.CanSendTo || this.IsDetailsOffered || this.IsContinueInCopyOffered || this.IsRollbackOffered || this.RemoveBlockFunc is not null;

    /// <summary>
    /// The classes of the content of the message, see ContentBlockComponent.razor.css: in a chat, the clamp
    /// of every message, which offers Show more or Show less once the message is longer than the clamp. An
    /// answer still being written has none, so it offers neither until it is complete.
    /// </summary>
    private string ClampClasses
    {
        get
        {
            if (!this.UsesChatLayout || this.IsBeingWritten)
                return string.Empty;

            return this.isClamped ? "message-clamp is-clamped" : "message-clamp";
        }
    }

    /// <summary>
    /// Takes the clamp from the message the chat hands over, or the one the message starts with: a
    /// prompt clamps from the start, an answer stays open. The chat decides anew only when it changes its
    /// mind, such as with Collapse all, so Show more holds until then.
    /// </summary>
    private void ApplyClampParameter()
    {
        if (!this.hasClampState)
        {
            this.hasClampState = true;
            this.isClamped = this.IsPromptBubble;
        }

        if (this.IsClamped is not { } isClampedByChat || isClampedByChat == this.lastIsClampedParameter)
            return;

        this.lastIsClampedParameter = isClampedByChat;
        this.isClamped = isClampedByChat;
    }

    /// <summary>
    /// Opens a clamped message, or clamps it again: right away, and the chat learns it. What the user looks
    /// at stays exactly where it is, see rememberMessageAnchor in app.js: Show more keeps the message, so
    /// it grows downward, and Show less keeps the row of the actions with its button under the pointer, so
    /// the start of the message comes down toward it. Otherwise, a long message which clamps would leave
    /// the view far below it.
    /// </summary>
    private async Task ToggleClampAsync()
    {
        var anchor = this.isClamped ? this.blockElement : this.actionsElement;
        if (await this.JsRuntime.TryInvokeVoidAsync(this.CircuitState, REMEMBER_MESSAGE_ANCHOR_FUNCTION, anchor, this.blockElement))
            this.mustRestoreAnchorAfterRender = true;

        this.isClamped = !this.isClamped;
        await this.IsClampedChanged.InvokeAsync(this.isClamped);
    }

    /// <summary>
    /// Lets the page tell whether the message is longer than the clamp, so that Show more appears only
    /// then, see watchClamp in app.js. Each element once.
    /// </summary>
    private async Task WatchClampIfNeededAsync()
    {
        if (!this.UsesChatLayout || string.IsNullOrEmpty(this.clampElement.Id) || this.clampElement.Id == this.watchedClampElementId)
            return;

        if (await this.JsRuntime.TryInvokeVoidAsync(this.CircuitState, WATCH_CLAMP_FUNCTION, this.clampElement))
            this.watchedClampElementId = this.clampElement.Id;
    }

    /// <summary>
    /// Whether the message is an answer still being written: from the request until its last word.
    /// </summary>
    /// <remarks>
    /// Its actions wait meanwhile. While the model writes text, a pulsing "Writing..." ends the steps of the
    /// answer, see IsWritingText.
    /// </remarks>
    private bool IsBeingWritten => this.Content.IsStreaming || this.Content.InitialRemoteWait;

    /// <summary>
    /// Whether the model writes the text of the answer right now: it streams, and neither thinks nor waits
    /// for a tool, whose own steps pulse meanwhile.
    /// </summary>
    /// <remarks>
    /// Otherwise, a pause of the stream would look like the end of the answer.
    /// </remarks>
    private static bool IsWritingText(ContentText text) => text is { IsStreaming: true, IsThinking: false, IsToolRunning: false };

    /// <summary>
    /// Whether the time of the message shows at the end of its actions: once it is complete, since an
    /// answer still being written has not settled yet.
    /// </summary>
    private bool ShowsTime => !this.IsBeingWritten;

    /// <summary>
    /// How long ago the message was written: the prompt when it was sent, the answer when it started.
    /// </summary>
    private string TimeSince => RelativeTime.Since(this.Time, DateTimeOffset.Now);

    /// <summary>
    /// The date and the time of the message, which the time since shows under the pointer.
    /// </summary>
    private string ExactTime => this.Time.LocalDateTime.ToString("g", I18N.I.Culture);

    /// <summary>
    /// Whether this message is a prompt in the layout of a chat, see <see cref="this.UsesChatLayout"/>. Its
    /// bubble has no header: the side already tells who wrote it.
    /// </summary>
    private bool IsPromptBubble => this.UsesChatLayout && this.Role is ChatRole.USER;

    /// <summary>
    /// The classes of the card, see ContentBlockComponent.razor.css: the bubble of a prompt in a chat,
    /// no frame for any other message there, and an outlined card everywhere else.
    /// </summary>
    private string CardClasses => this.IsPromptBubble ? "prompt-bubble" : this.UsesChatLayout ? "frameless-message" : "rounded-lg";

    /// <summary>
    /// The classes of the message and its actions, see ContentBlockComponent.razor.css.
    /// </summary>
    private string BlockClasses
    {
        get
        {
            var classes = "message-block";

            // The sizes of the chat view apply to a chat only, see --button-height-row in app.css:
            if (this.UsesChatLayout)
                classes += " is-chat";

            if (this.IsPromptBubble)
                classes += " is-prompt";

            if (this.SettingsManager.IsDarkMode)
                classes += " is-dark";

            if (this.AreActionsOnHoverOnly)
                classes += " has-hover-actions";

            if (this.isMenuOpen)
                classes += " is-menu-open";

            if (this.IsBeingWritten)
                classes += " is-being-written";

            return string.IsNullOrWhiteSpace(this.Class) ? classes : $"{classes} {this.Class}";
        }
    }

    /// <summary>
    /// Keeps the actions in sight while their menu is open, since the pointer leaves the message for the menu.
    /// </summary>
    private void MenuOpenChanged(bool isOpen) => this.isMenuOpen = isOpen;

    /// <summary>
    /// Renders anew once a minute, so the time since the message follows the clock. The render check
    /// lets the message through only when that time reads differently, see <see cref="this.CreateRenderHash"/>.
    /// </summary>
    private void OnMinutePassed() => this.InvokeAsync(this.StateHasChanged).Observe($"{nameof(ContentBlockComponent)}: following the clock");

    /// <summary>
    /// The files this block holds, tables, code blocks, and formulas, so that the export menu can offer each of them.
    /// </summary>
    /// <remarks>
    /// Cached the same way the Markdown render plan is: reading the files means parsing the whole
    /// message, and a block re-renders for reasons which have nothing to do with its text, such as
    /// switching the theme, which would parse every message of a long chat again.
    ///
    /// The files are read from the text the render plan shows, not from the message as stored. A
    /// code block the chat renders finds its file by where it stands in that text, and an answer of
    /// raw HTML only becomes a code block there.
    /// </remarks>
    private IReadOnlyList<MessageFile> MessageFiles
    {
        get
        {
            if (!this.Content.TryGetMarkdownText(out var markdown))
                return [];

            if (ReferenceEquals(this.cachedMessageFilesInput, markdown) || string.Equals(this.cachedMessageFilesInput, markdown, StringComparison.Ordinal))
                return this.cachedMessageFiles;

            this.cachedMessageFilesInput = markdown;
            this.cachedMessageFiles = PlainFileExport.ExtractFiles(this.GetMarkdownRenderPlan(markdown), this.csvSeparator);
            return this.cachedMessageFiles;
        }
    }

    /// <summary>
    /// The files whose code blocks get a button to save them: all files of this block, as long as its
    /// code blocks can be saved.
    /// </summary>
    /// <remarks>
    /// In a long answer, the user would otherwise have to scroll from the code block up to the export
    /// menu. The button saves the very file the menu offers for the block, under the same name.
    /// </remarks>
    private IReadOnlyList<MessageFile> FilesWithSaveButton => this.CanSaveCodeBlocks ? this.MessageFiles : [];

    /// <summary>
    /// Names the button which saves a file at its code block, e.g., "Save as Python (.py)".
    /// </summary>
    private string SaveAsLabel(MessageFile file) => string.Format(T("Save as {0}"), file.ToName());

    /// <summary>
    /// Names one file in the export menu.
    /// </summary>
    /// <remarks>
    /// Tables and code blocks are named apart, just as they are counted apart. With a single file of
    /// its kind its type alone says everything. As soon as an answer holds more than one, the user
    /// has to be able to tell them apart: the heading above a file does that, unless it is missing
    /// or two files of the kind share one. Then the type still does, as long as no other file of
    /// the kind shares it, such as one block of Python next to one of Rust; otherwise we count them.
    /// A code block always says that it is one, because the menu offers the entire answer as a web
    /// page or a LaTeX document right below, and the two entries must not read alike.
    /// </remarks>
    private string ExportLabel(MessageFile file)
    {
        var isTable = file.Format.IsTabular;
        var filesOfItsKind = this.MessageFiles.Where(entry => entry.Format.IsTabular == isTable).ToList();
        var extensionOrName = file.ToFileExtensionOrName();
        var typeName = file.ToName();

        //
        // The caption is the heading the model wrote, so it already carries the language of the
        // answer and needs no translation of ours. Only the fallback, where we have to count the
        // files ourselves, is our own wording.
        //
        string name;
        if (filesOfItsKind.Count < 2)
            name = typeName;
        else if (!string.IsNullOrWhiteSpace(file.Caption) && filesOfItsKind.Count(entry => string.Equals(entry.Caption, file.Caption, StringComparison.Ordinal)) is 1)
            name = $"{file.Caption} ({extensionOrName})";
        else if (filesOfItsKind.Count(entry => string.Equals(entry.ToName(), typeName, StringComparison.Ordinal)) is 1)
            name = typeName;
        else
            return isTable
                ? string.Format(T("Table {0} ({1})"), file.Ordinal, extensionOrName)
                : string.Format(T("Code block {0} ({1})"), file.Ordinal, extensionOrName);

        return isTable ? name : string.Format(T("Code block: {0}"), name);
    }

    /// <summary>
    /// The files this block holds by kind, tables first, for an answer with more files than the
    /// export menu lists one by one.
    /// </summary>
    /// <remarks>
    /// An answer with many code blocks, a tutorial for example, would otherwise push the formats
    /// for the entire answer out of sight. Each submenu keeps the order of the answer, so "Code
    /// block 3" is the third entry of its submenu as well.
    /// </remarks>
    private IEnumerable<IGrouping<bool, MessageFile>> MessageFilesByKind => this.MessageFiles.GroupBy(file => file.Format.IsTabular).OrderByDescending(isTable => isTable.Key);

    /// <summary>
    /// Names the submenu of one kind of files in the export menu, with the number of its files.
    /// </summary>
    private string ExportGroupLabel(IGrouping<bool, MessageFile> filesOfAKind)
    {
        var count = filesOfAKind.Count().CompactCount();
        return filesOfAKind.Key ? string.Format(T("Tables ({0})"), count) : string.Format(T("Code blocks ({0})"), count);
    }

    /// <summary>
    /// Returns the icon of the submenu of one kind of files in the export menu.
    /// </summary>
    private static string ExportGroupIcon(IGrouping<bool, MessageFile> filesOfAKind) => filesOfAKind.Key ? FileExportFormat.CSV.Icon : FileExportFormat.SOURCE_CODE.Icon;

    /// <summary>
    /// What the export offers, falling back to the chat wording when nobody named it.
    /// </summary>
    private string EffectiveExportTitle => this.ExportTitle ?? this.T("Export AI response");

    #region Overrides of ComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.RegisterStreamingEvents();
        RelativeTime.MinutePassed += this.OnMinutePassed;
        await base.OnInitializedAsync();

        //
        // Which separator a CSV needs depends on the language, and asking for the language means
        // waiting for the settings. The first render therefore uses the comma we start with; once
        // we know better, we ask for another render. Nobody can have opened the export menu in
        // between, so no file is ever written with the wrong separator.
        //
        var languagePlugin = await this.SettingsManager.GetActiveLanguagePlugin();
        var separator = CsvWriter.SeparatorFor(languagePlugin.IETFTag);
        if (separator == this.csvSeparator)
            return;

        this.csvSeparator = separator;
        this.cachedMessageFilesInput = string.Empty;
        this.cachedMessageFiles = [];
        await this.InvokeAsync(this.StateHasChanged);
    }

    protected override Task OnParametersSetAsync()
    {
        this.RegisterStreamingEvents();
        this.ApplyClampParameter();
        return base.OnParametersSetAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await this.SyncMathRenderIfNeededAsync();
        await this.WatchClampIfNeededAsync();
        if (this.mustRestoreAnchorAfterRender)
        {
            this.mustRestoreAnchorAfterRender = false;
            await this.JsRuntime.TryInvokeVoidAsync(this.CircuitState, RESTORE_CHAT_ANCHOR_FUNCTION);
        }

        await base.OnAfterRenderAsync(firstRender);
    }

    /// <inheritdoc />
    protected override bool ShouldRender()
    {
        var currentRenderHash = this.CreateRenderHash();
        if (!this.hasRenderHash || currentRenderHash != this.lastRenderHash)
        {
            this.lastRenderHash = currentRenderHash;
            this.hasRenderHash = true;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Gets called when the content stream ended.
    /// </summary>
    private async Task AfterStreaming()
    {
        // Might be called from a different thread, so we need to invoke the UI thread:
        await this.InvokeAsync(async () =>
        {
            //
            // Issue we try to solve: When the content changes during streaming,
            // Blazor might fail to see all changes made to the render tree.
            // This happens mostly when Markdown code blocks are streamed.
            //
            
            // Hide the content for a short time:
            this.HideContent = true;
            
            // Let Blazor update the UI, i.e., to see the render tree diff:
            this.StateHasChanged();
            
            // Show the content again:
            this.HideContent = false;
            
            // Let Blazor update the UI, i.e., to see the render tree diff:
            this.StateHasChanged();
            

            // Inform the chat that the streaming is done:
            await MessageBus.INSTANCE.SendMessage<bool>(this, Event.CHAT_STREAMING_DONE);
        });
    }

    private void RegisterStreamingEvents()
    {
        this.Content.StreamingDone = this.AfterStreaming;
        this.Content.StreamingEvent = () => this.InvokeAsync(this.StateHasChanged);
    }

    private int CreateRenderHash()
    {
        var hash = new HashCode();
        hash.Add(this.Role);
        hash.Add(this.Type);
        hash.Add(this.Time);
        hash.Add(this.Class);
        hash.Add(this.IsLastContentBlock);
        hash.Add(this.IsSecondToLastBlock);
        hash.Add(this.AreActionsOnHoverOnly);
        hash.Add(this.UsesChatLayout);
        hash.Add(this.Author);
        hash.Add(this.isMenuOpen);
        hash.Add(this.isClamped);
        hash.Add(this.TimeSince);
        hash.Add(this.HideContent);
        hash.Add(this.SettingsManager.IsDarkMode);
        hash.Add(this.RegenerateEnabled());
        hash.Add(this.BlockActionsEnabled());
        hash.Add(this.Content.InitialRemoteWait);
        hash.Add(this.Content.IsStreaming);
        hash.Add(this.Content.FileAttachments.Count);
        hash.Add(this.Content.Sources.Count);
        hash.Add(this.SendToFunc is not null);
        hash.Add(this.SendToDestinations.Count);
        foreach (var destination in this.SendToDestinations)
            hash.Add(destination);

        switch (this.Content)
        {
            case ContentText text:
                var textValue = text.Text;
                hash.Add(textValue.Length);
                hash.Add(textValue.GetHashCode(StringComparison.Ordinal));
                hash.Add(text.Sources.Count);
                hash.Add(text.SourcePassages.Count);
                hash.Add(text.ToolInvocations.Count);
                hash.Add(text.End);
                hash.Add(text.Presentation?.Kind);
                hash.Add(text.Presentation?.GetDataHashCode() ?? 0);
                hash.Add(text.IsThinking);
                hash.Add(text.ToolRuntimeStatus.IsRunning);
                hash.Add(text.ToolRuntimeStatus.Message);
                hash.Add(text.ThinkingSteps.Count);
                hash.Add(text.IsToolRunning);
                hash.Add(text.ToolCallTextLengths.Count);

                // The instance, not only whether there is one: a call may wait right after the one before.
                hash.Add(text.PendingToolApproval);
                hash.Add(text.PendingToolApproval?.IsAnswered);
                hash.Add(this.expandedToolInvocations.Count);
                foreach (var expandedInvocation in this.expandedToolInvocations.Order())
                    hash.Add(expandedInvocation);
                foreach (var invocation in text.ToolInvocations)
                {
                    hash.Add(invocation.Order);
                    hash.Add(invocation.ToolId);
                    hash.Add(invocation.Status);
                    hash.Add(invocation.Approval);
                    hash.Add(invocation.StatusMessage);
                    hash.Add(invocation.Result);
                    hash.Add(invocation.JsonResult is not null);
                    hash.Add(invocation.Arguments.Count);
                    foreach (var argument in invocation.Arguments)
                    {
                        hash.Add(argument.Key);
                        hash.Add(argument.Value);
                    }
                }
                break;

            case ContentImage image:
                hash.Add(image.SourceType);
                hash.Add(image.Source);
                break;
        }

        return hash.ToHashCode();
    }

    #endregion
    
    /// <summary>
    /// The class of the status a tool call row shows: only a call which failed, was blocked, or was declined
    /// by the user has one, since every other call simply ran.
    /// </summary>
    private static string TraceStatusClass(ToolInvocationTraceStatus status) => status switch
    {
        ToolInvocationTraceStatus.ERROR => "mud-error-text",
        ToolInvocationTraceStatus.BLOCKED => "mud-warning-text",
        ToolInvocationTraceStatus.DECLINED => "mud-error-text",
        _ => string.Empty,
    };

    private string GetTraceStatusText(ToolInvocationTrace trace) => trace.Status switch
    {
        ToolInvocationTraceStatus.SUCCESS => this.T("Executed"),
        ToolInvocationTraceStatus.ERROR => this.T("Failed"),
        ToolInvocationTraceStatus.BLOCKED => this.T("Blocked"),
        ToolInvocationTraceStatus.DECLINED => this.T("Declined"),
        _ => this.T("Unknown"),
    };

    /// <summary>
    /// Why an answer which stopped early is incomplete, or nothing for a complete one, see ContentText.End.
    /// </summary>
    private string IncompleteAnswerNote(ContentText textContent) => textContent.End switch
    {
        ToolCallingRoundEnd.COMPLETE => string.Empty,
        ToolCallingRoundEnd.TOKEN_LIMIT => this.T("Incomplete: the model reached its limit of output tokens."),
        _ => this.T("Incomplete: the connection to the provider ended before the answer was complete."),
    };

    private IReadOnlyList<ToolInvocationTrace> GetToolInvocations() => this.Content is ContentText textContent
        ? textContent.ToolInvocations.OrderBy(x => x.Order).ToList()
        : [];

    /// <summary>
    /// The labels in the author line, one for each place the data of the tools went: the internet first,
    /// then the services configured in AI Studio, such as the data sources, then this computer alone.
    /// Each names its tools once, in the order of their first call, so that it is clear at a glance
    /// whether anything went to the internet. A search of the data sources names the data sources it
    /// searched instead, which say more than the name of the tool. The classic process, which searches
    /// the data sources with every message, calls no tool, so its data sources stay out of the labels.
    /// </summary>
    private IReadOnlyList<(string Icon, string Title, IReadOnlyList<string> Names)> ToolsLabels
    {
        get
        {
            var toTheInternet = new List<string>();
            var toConfiguredServices = new List<string>();
            var onThisComputer = new List<string>();
            foreach (var invocation in this.GetToolInvocations())
            {
                var names = this.OutboundDataOf(invocation) switch
                {
                    ToolOutboundData.NONE => onThisComputer,
                    ToolOutboundData.CONFIGURED_SERVICE => toConfiguredServices,
                    _ => toTheInternet,
                };

                var searchedDataSources = invocation.ToolId is ToolSelectionRules.SEMANTIC_SEARCH_TOOL_ID ? SearchedDataSourceNames(invocation) : [];
                foreach (var name in searchedDataSources.Count > 0 ? searchedDataSources : [invocation.ToolName])
                    if (!string.IsNullOrWhiteSpace(name) && !names.Contains(name, StringComparer.Ordinal))
                        names.Add(name);
            }

            var labels = new List<(string Icon, string Title, IReadOnlyList<string> Names)>();
            if (toTheInternet.Count > 0)
                labels.Add((AppIcons.TOOLS_TO_THE_INTERNET, this.T("Internet"), toTheInternet));

            if (toConfiguredServices.Count > 0)
                labels.Add((AppIcons.TOOLS_TO_CONFIGURED_SERVICES, this.T("Configured services"), toConfiguredServices));

            if (onThisComputer.Count > 0)
                labels.Add((AppIcons.TOOLS_ON_THIS_COMPUTER, this.T("This computer only"), onThisComputer));

            return labels;
        }
    }

    /// <summary>
    /// Where the data of a tool call went, as its tool declares it. A tool which no longer exists counts
    /// as the most open, as every tool does which declares nothing.
    /// </summary>
    /// <param name="invocation">The call of the tool.</param>
    /// <returns>Where the data of the call went.</returns>
    private ToolOutboundData OutboundDataOf(ToolInvocationTrace invocation) =>
        this.ToolRegistry.GetDefinition(invocation.ToolId) is { } definition && this.ToolRegistry.GetImplementation(definition.ImplementationKey) is { } implementation
            ? implementation.OutboundData
            : ToolOutboundData.MODEL_CHOSEN_ADDRESSES;

    /// <summary>
    /// The data sources a semantic search searched, as its result names them for the model. A data source
    /// whose server could not be reached is named without an ID, since it was not searched, and stays out.
    /// </summary>
    /// <param name="invocation">The call of the semantic search.</param>
    /// <returns>The names of the data sources, or none when the result names none.</returns>
    private static IReadOnlyList<string> SearchedDataSourceNames(ToolInvocationTrace invocation)
    {
        if (invocation.JsonResult is not JsonObject { } result || result["data_sources"] is not JsonArray dataSources)
            return [];

        var names = new List<string>();
        foreach (var dataSource in dataSources)
            if (dataSource is JsonObject { } searched && searched["id"] is not null && searched["name"] is JsonValue nameValue && nameValue.TryGetValue<string>(out var name))
                names.Add(name);

        return names;
    }

    /// <summary>
    /// The text of a label in the author line: its names while there are one or two, from three on the
    /// first and how many more, such as "Web search +2".
    /// </summary>
    /// <param name="names">The names of the label.</param>
    /// <returns>The text of the label.</returns>
    private static string ToolsLabelText(IReadOnlyList<string> names) => names.Count <= 2
        ? string.Join(", ", names)
        : string.Format(I18N.I.Culture, "{0} +{1}", names[0], names.Count - 1);

    /// <summary>
    /// Where the data of a label went and everything it names, for its tooltip, which shows the label in
    /// full, such as "Internet: Web search, Read web page".
    /// </summary>
    /// <param name="title">Where the data went.</param>
    /// <param name="names">The names of the label.</param>
    /// <returns>The tooltip of the label.</returns>
    private static string ToolsLabelTooltip(string title, IReadOnlyList<string> names) => $"{title}: {string.Join(", ", names)}";

    /// <summary>
    /// The answer as it came about, in the order it happened: each step of thinking, each part of the text,
    /// and each tool call, where they happened. What the model wrote between its tool calls is part of the
    /// answer like everything else it wrote. While the answer is written, every part is only ever added at
    /// the end, so that nothing moves.
    /// </summary>
    /// <remarks>
    /// A part of the text is given by where it starts and ends in the text of the answer. A text which the
    /// render plan does not show as it is, such as raw HTML wrapped into a code block, cannot be cut; the
    /// steps then come first, and the whole text after them.<br/><br/>
    ///
    /// A complete answer which knows for none of its tool calls where its text stood, since it was written
    /// before AI Studio stored that, see ContentText.ToolCallTextLengths, shows its steps first and its
    /// text after them, as AI Studio showed tool calls before: a model mostly calls its tools before it
    /// answers. While an answer is written, a call whose place is not noted yet stands after the text so
    /// far, which is where the next chunk notes it.
    /// </remarks>
    private IReadOnlyList<AnswerStep> Flow
    {
        get
        {
            if (this.Content is not ContentText text)
                return [];

            var content = text.Text;
            var lengths = text.ToolCallTextLengths;
            var thinkingSteps = text.ThinkingSteps;
            var toolCalls = this.GetToolInvocations();
            var canCutText = this.Content.IsStreaming || this.GetMarkdownRenderPlan(content).Source.Length == content.Length;
            var flow = new List<AnswerStep>(2 * (thinkingSteps.Count + toolCalls.Count) + 1);
            var start = 0;
            var nextThinkingStep = 0;
            for (var toolCall = 0; toolCall < toolCalls.Count; toolCall++)
            {
                AddThinkingSteps(toolCall);
                AddText(toolCall < lengths.Count ? lengths[toolCall] : this.Content.IsStreaming || lengths.Count > 0 ? content.Length : 0);
                flow.Add(new(null, toolCalls[toolCall], 0, 0));
            }

            AddThinkingSteps(int.MaxValue);
            AddText(content.Length);
            if (!canCutText)
                flow.Add(new(null, null, 0, int.MaxValue));

            return flow;

            void AddThinkingSteps(int toolCallsBefore)
            {
                while (nextThinkingStep < thinkingSteps.Count && thinkingSteps[nextThinkingStep].ToolCallsBefore <= toolCallsBefore)
                {
                    var step = thinkingSteps[nextThinkingStep++];
                    AddText(step.TextLength);
                    flow.Add(new(step, null, 0, 0));
                }
            }

            void AddText(int end)
            {
                end = Math.Clamp(end, start, content.Length);
                if (canCutText && end > start)
                    flow.Add(new(null, null, start, end));

                start = end;
            }
        }
    }

    /// <summary>
    /// A part of the text as it streams in: without the think tags at the start of the answer, without the
    /// notes of AI Studio a model may write itself, which the complete answer drops as well, see
    /// StringExtensions.RemoveTextNotMeantForUser and ContentText.CompleteText, and without the runs of blank
    /// lines a model often writes after thinking or between its rounds. Empty for a part with nothing but
    /// blank space, which then shows nothing.
    /// </summary>
    private string StreamedText(int start, int end)
    {
        //
        // One reading of the text: it is written on another thread, and the answer trims it once it is
        // complete, so a second reading may be shorter than the first.
        //
        var content = (this.Content as ContentText)?.Text ?? string.Empty;
        end = Math.Min(end, content.Length);
        if (start >= end)
            return string.Empty;

        // The think tags stand at the start of the answer only:
        var part = content[start..end];
        part = start is 0 ? part.RemoveTextNotMeantForUser() : ToolCallHistoryNote.RemoveNotesWrittenByModel(part);
        return ManyLineBreaks().Replace(part.Trim(), "\n\n");
    }

    /// <summary>
    /// The pieces of the render plan which show a part of the complete text: its Markdown cut to the part,
    /// keeping its place in the text for its files, and its formulas which start within it.
    /// </summary>
    private static IEnumerable<(MarkdownRenderSegment Segment, string Content, int Start)> RenderedPart(MarkdownRenderPlan renderPlan, int start, int end)
    {
        foreach (var segment in renderPlan.Segments)
        {
            var segmentEnd = segment.Start + segment.Length;
            if (segment.Type is MarkdownRenderSegmentType.MARKDOWN)
            {
                var partStart = Math.Max(segment.Start, start);
                var partEnd = Math.Min(segmentEnd, end);
                if (partEnd > partStart)
                    yield return (segment, renderPlan.Source[partStart..partEnd], partStart);
            }
            else if (segment.Start >= start && segment.Start < end)
                yield return (segment, segment.GetContent(renderPlan.Source), segment.Start);
        }
    }

    /// <summary>
    /// Three or more line breaks in a row, which read as one blank line.
    /// </summary>
    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ManyLineBreaks();

    /// <summary>
    /// Whether the model is thinking in this step right now, which is then the last one.
    /// </summary>
    private bool IsRunning(ThinkingStep step) => this.Content is ContentText { IsThinking: true, ThinkingSteps: { Count: > 0 } steps } && ReferenceEquals(steps[^1], step);

    /// <summary>
    /// How long the model thought, such as 12 s.
    /// </summary>
    private static string ThinkingDuration(TimeSpan duration) => ElapsedTime.Format(duration < MIN_THINKING_DURATION ? MIN_THINKING_DURATION : duration);

    /// <summary>
    /// What a tool call was used for, as its row shows it: the first argument the model gave it, such as
    /// the search query or the address of the page, shortened to one line. A hidden argument stays out.
    /// </summary>
    private static string ToolCallPurpose(ToolInvocationTrace invocation) =>
        invocation.Arguments.Values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value) && value != ToolExecutor.MASKED_ARGUMENT)?.Shorten(MAX_TOOL_CALL_PURPOSE_LENGTH) ?? string.Empty;

    /// <summary>
    /// Who wrote this answer, or null for a prompt and for an answer written before AI Studio stored it.
    /// </summary>
    private AnswerAuthor? Author => (this.Content as ContentText)?.Author;

    /// <summary>
    /// The author above an answer: the model, or the role for an answer which does not know its model.
    /// </summary>
    private string AuthorName => this.Author?.ToAuthorName() ?? this.Role.Name;

    /// <summary>
    /// Which kind of provider wrote this answer, such as OpenAI or a self-hosted server, which the logo in
    /// front of the answer shows; the author line names the provider as it was configured.
    /// </summary>
    private string AuthorProviderName => this.Author?.ProviderType.Name ?? this.Role.Name;

    /// <summary>
    /// The provider which wrote this answer, as long as it still exists, for an icon of its own.
    /// Otherwise, the logo of its kind stands in.
    /// </summary>
    private AIStudio.Settings.Provider? AuthorProviderSettings => this.Author is { } author && this.SettingsManager.GetProviderById(author.ProviderId) is var provider && provider != AIStudio.Settings.Provider.NONE
        ? provider
        : null;

    /// <summary>
    /// Whether the menu of this message offers its details, which every answer has.
    /// </summary>
    private bool IsDetailsOffered => this.Role is ChatRole.AI && this.Content is ContentText;

    /// <summary>
    /// When the answer was asked for: the time of day on the same day, else the date as well.
    /// </summary>
    private string StartedTime
    {
        get
        {
            var started = this.Time.LocalDateTime;
            return started.ToString(started.Date == DateTime.Today ? "T" : "G", I18N.I.Culture);
        }
    }

    /// <summary>
    /// When the answer was asked for, and how long it took once it is complete, such as "14:31:48, took 12 s".
    /// An answer written before AI Studio stored its end shows its start only.
    /// </summary>
    private string StartedText => (this.Content as ContentText)?.CompletedAt is { } completedAt
        ? string.Format(this.T("{0}, took {1}"), this.StartedTime, ElapsedTime.Format(completedAt - this.Time))
        : this.StartedTime;

    private bool IsToolInvocationExpanded(int order) => this.expandedToolInvocations.Contains(order);

    private void ToggleToolInvocation(int order)
    {
        if (!this.expandedToolInvocations.Add(order))
            this.expandedToolInvocations.Remove(order);
    }

    private string GetToolInvocationResult(ToolInvocationTrace invocation) => string.IsNullOrWhiteSpace(invocation.Result)
        ? this.T("No result")
        : invocation.Result;

    private MarkdownRenderPlan GetMarkdownRenderPlan(string text)
    {
        if (ReferenceEquals(this.cachedMarkdownRenderPlanInput, text) || string.Equals(this.cachedMarkdownRenderPlanInput, text, StringComparison.Ordinal))
            return this.cachedMarkdownRenderPlan;

        this.cachedMarkdownRenderPlanInput = text;
        this.cachedMarkdownRenderPlan = MarkdownRenderPlanner.Build(text);
        return this.cachedMarkdownRenderPlan;
    }

    private async Task SyncMathRenderIfNeededAsync()
    {
        if (this.isDisposed)
            return;

        if (!this.TryGetCompletedMathRenderState(out var mathRenderSignature))
        {
            await this.DisposeMathContainerIfNeededAsync();
            return;
        }

        if (string.Equals(this.lastMathRenderSignature, mathRenderSignature, StringComparison.Ordinal))
            return;

        //
        // Remember what the browser shows only when it really got the call: otherwise, a call which was
        // lost while the connection was down would make us skip the math rendering after the reconnect.
        //
        if (!await this.JsRuntime.TryInvokeVoidAsync(this.CircuitState, CHAT_MATH_SYNC_FUNCTION, this.mathContentContainer, mathRenderSignature))
            return;

        this.lastMathRenderSignature = mathRenderSignature;
        this.hasActiveMathContainer = true;
    }

    private async Task DisposeMathContainerIfNeededAsync()
    {
        if (!this.hasActiveMathContainer)
        {
            this.lastMathRenderSignature = string.Empty;
            return;
        }

        await this.JsRuntime.TryInvokeVoidAsync(this.CircuitState, CHAT_MATH_DISPOSE_FUNCTION, this.mathContentContainer);

        this.hasActiveMathContainer = false;
        this.lastMathRenderSignature = string.Empty;
    }

    private bool TryGetCompletedMathRenderState(out string mathRenderSignature)
    {
        mathRenderSignature = string.Empty;

        if (this.HideContent || this.Type is not ContentType.TEXT || this.Content.IsStreaming || this.Content is not ContentText textContent || textContent.InitialRemoteWait)
            return false;

        var renderPlan = this.GetMarkdownRenderPlan(textContent.Text);
        mathRenderSignature = CreateMathRenderSignature(renderPlan);
        return !string.IsNullOrEmpty(mathRenderSignature);
    }

    private static string CreateMathRenderSignature(MarkdownRenderPlan renderPlan)
    {
        var hash = new HashCode();
        var mathSegmentCount = 0;

        foreach (var segment in renderPlan.Segments)
        {
            if (segment.Type is not MarkdownRenderSegmentType.MATH_BLOCK)
                continue;

            mathSegmentCount++;
            hash.Add(segment.Start);
            hash.Add(segment.Length);
            hash.Add(segment.GetContent(renderPlan.Source).GetHashCode(StringComparison.Ordinal));
        }

        return mathSegmentCount == 0
            ? string.Empty
            : $"{mathSegmentCount}:{hash.ToHashCode()}";
    }

    private async Task RemoveBlock()
    {
        if (this.RemoveBlockFunc is null || !this.BlockActionsEnabled())
            return;
        
        if (await this.ConfirmAsync(T("Remove Message"), TA("Do you really want to remove this message?")))
            await this.RemoveBlockFunc(this.Content);
    }

    /// <summary>
    /// Asks before an action on this message which deletes something, in the window which asks before
    /// deleting a chat or a workspace, see ConfirmDialog, so that every such question of the app looks alike.
    /// </summary>
    /// <param name="title">The title of the question.</param>
    /// <param name="message">What the action deletes.</param>
    /// <returns>True when the user confirmed.</returns>
    private async Task<bool> ConfirmAsync(string title, string message)
    {
        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            { x => x.Message, message },
        };

        var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(title, dialogParameters, Dialogs.DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        return dialogResult is { Canceled: false };
    }

    private async Task SendTo(Tools.Components destination)
    {
        if (this.SendToFunc is null || !this.IsSendToEnabled)
            return;

        await this.SendToFunc(this.Content, destination);
    }
    
    /// <summary>
    /// Exports the entire message, ending with the notice that AI generated it when that is switched on.
    /// </summary>
    /// <param name="format">The format to write.</param>
    /// <param name="documentTemplate">The template to export into; null to write the document without one.</param>
    private async Task ExportDocument(FileExportFormat format, DocumentTemplate? documentTemplate = null)
    {
        try
        {
            //
            // The format itself knows who writes it, so we do not have to keep a list of formats
            // here which would fall out of sync with the one in FileExportFormatExtensions.
            //
            var disclosureService = this.GetsAIGeneratedContentDisclosure ? this.DisclosureService : null;
            if (format.UsesPandoc)
            {
                // Only what a model wrote passes the prompt injection filter:
                var source = this.ExportSourceFunc?.Invoke() is { } host ? host with { IsWrittenByModel = this.Role is ChatRole.AI } : null;
                var filling = DocumentExportFilling.Of(source, this.DocumentTemplateFilling, this.PromptInjectionGuard, this.SettingsManager);
                await DocumentExport.ToDocument(this.RustService, this.PandocAvailability, disclosureService, this.EffectiveExportTitle, format, this.Content, this.ExportFileName, documentTemplate, filling);
            }
            else if (this.Content.TryGetExportMarkdown(out var markdown))
                await PlainFileExport.ToFile(this.RustService, this.EffectiveExportTitle, format, disclosureService?.AddDisclosureToMarkdown(markdown) ?? markdown, this.ExportFileName);
        }
        catch (ArgumentOutOfRangeException e)
        {
            await this.ReportUnknownExportFormat(e, format);
        }
    }

    /// <summary>
    /// Exports one file out of the message, along with the sources the answer rests on wherever its
    /// format has room for them.
    /// </summary>
    /// <remarks>
    /// Unlike the entire message, the file never gets the notice that AI generated it. It is meant for
    /// a program as often as for a reader, a table or a web page for instance, and one sentence more
    /// would break most of them.
    /// </remarks>
    private async Task ExportFile(MessageFile file)
    {
        try
        {
            //
            // A message of the user is no AI response, so the save dialog takes the label of the
            // button at the code block as its title instead:
            //
            var dialogTitle = this.Role is ChatRole.AI ? this.EffectiveExportTitle : this.SaveAsLabel(file);
            var fileName = string.IsNullOrWhiteSpace(file.Caption) ? this.ExportFileName : file.Caption;
            await PlainFileExport.ToFile(this.RustService, dialogTitle, file, this.Content.ToExportContent(file), fileName);
        }
        catch (ArgumentOutOfRangeException e)
        {
            await this.ReportUnknownExportFormat(e, file.Format);
        }
    }

    private async Task ReportUnknownExportFormat(ArgumentOutOfRangeException exception, FileExportFormat format)
    {
        await this.MessageBus.SendError(new(AppIcons.ERROR, string.Format(this.T("Failed to export this message, because the file format '{0}' is unknown."), format)));
        this.Logger.LogError(exception, "Failed to export the content, because no exporter writes the format {ExportFormat}.", format);
    }
    
    private async Task RegenerateBlock()
    {
        if (this.RegenerateFunc is null || !this.BlockActionsEnabled())
            return;
        
        if(this.Role is not ChatRole.AI)
            return;
        
        if (await this.ConfirmAsync(T("Regenerate Message"), TA("Do you really want to regenerate this message?")))
            await this.RegenerateFunc(this.Content);
    }

    private async Task RollbackBlock()
    {
        if (this.RollbackFunc is null || this.Role is not ChatRole.AI || !this.BlockActionsEnabled())
            return;

        if (await this.ConfirmAsync(T("Continue from here?"), TA("All later messages and their attachments are deleted for good. To keep them, choose \u201cContinue in a copy from here\u201d instead.")))
            await this.RollbackFunc(this.Content);
    }

    private async Task ContinueInCopy()
    {
        if (this.ContinueInCopyFunc is null || !this.IsContinueInCopyEnabled())
            return;

        await this.ContinueInCopyFunc(this.Content);
    }
    
    private async Task EditLastBlock()
    {
        if (this.EditLastBlockFunc is null || !this.BlockActionsEnabled())
            return;
        
        if(this.Role is not ChatRole.USER)
            return;
        
        await this.EditLastBlockFunc(this.Content);
    }
    
    private async Task EditLastUserBlock()
    {
        if (this.EditLastUserBlockFunc is null || !this.BlockActionsEnabled())
            return;
        
        if(this.Role is not ChatRole.USER)
            return;
        
        if (await this.ConfirmAsync(T("Edit Message"), TA("Do you really want to edit this message? In order to edit this message, the AI response will be deleted.")))
            await this.EditLastUserBlockFunc(this.Content);
    }
    
    private async Task OpenAttachmentsDialog()
    {
        // Like every other change to a message, not while an answer is being written into the chat:
        var canRemove = this.RemoveAttachmentsFunc is not null && this.BlockActionsEnabled();
        var attachments = this.Content.FileAttachments.ToList();
        var keptAttachments = await ReviewAttachmentsDialog.OpenDialogAsync(this.DialogService, attachments.ToHashSet(), canRemove: canRemove);
        var removedAttachments = attachments.Where(attachment => !keptAttachments.Contains(attachment)).ToList();
        if (removedAttachments.Count > 0 && this.RemoveAttachmentsFunc is not null)
            await this.RemoveAttachmentsFunc(this.Content, removedAttachments);
    }

    protected override async ValueTask DisposeResourcesAsync()
    {
        if (this.isDisposed)
            return;

        this.isDisposed = true;
        RelativeTime.MinutePassed -= this.OnMinutePassed;

        //
        // Our handlers close over this component, while the content belongs to the chat thread and
        // outlives us. We only detach what is still ours, though: when this content is streaming
        // again, another component has registered its own handlers in the meantime.
        //
        if (this.Content.StreamingDone == this.AfterStreaming)
            this.Content.ResetStreamingHandlers();

        await this.DisposeMathContainerIfNeededAsync();
    }
}