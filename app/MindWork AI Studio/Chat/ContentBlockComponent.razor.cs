using AIStudio.Chat.Charts;
using AIStudio.Components;
using AIStudio.Dialogs;
using AIStudio.Settings;
using AIStudio.Tools.CalculationResults;
using AIStudio.Tools.DocumentTemplateFilling;
using AIStudio.Tools.Security;
using AIStudio.Tools.Services;
using AIStudio.Tools.ToolCallingSystem;
using Microsoft.AspNetCore.Components;

namespace AIStudio.Chat;

/// <summary>
/// The UI component for a chat content block, i.e., for any IContent.
/// </summary>
public partial class ContentBlockComponent : MSGComponentBase
{
    private const string CHAT_MATH_SYNC_FUNCTION = "chatMath.syncContainer";
    private const string CHAT_MATH_DISPOSE_FUNCTION = "chatMath.disposeContainer";

    /// <summary>
    /// How many files of an answer the export menu lists one by one; beyond that, it groups them by kind.
    /// </summary>
    private const int MAX_FILES_WITHOUT_SUBMENUS = 5;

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

    /// <summary>
    /// Gives the calculation results which tools stored with the chat, so that the user can look at those of this answer.
    /// </summary>
    /// <remarks>
    /// Null hides everything which shows or exports them: only a chat has a folder with the files of such results, while
    /// the thread of an assistant keeps none.
    /// </remarks>
    [Parameter]
    public Func<CalculationResultStore?>? ResultStoreFunc { get; set; }

    /// <summary>
    /// The chat this block belongs to, so that the user can undo what its answer changed in mailboxes.
    /// </summary>
    /// <remarks>
    /// Null hides these changes: only a chat makes any, and the thread of an assistant is none.
    /// </remarks>
    [Parameter]
    public Guid? ChatId { get; set; }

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
    private SourcesList? sourcesList;
    private string lastMathRenderSignature = string.Empty;
    private bool hasActiveMathContainer;
    private bool isDisposed;
    private bool showToolTrace;
    private readonly HashSet<int> expandedToolInvocations = [];

    /// <summary>
    /// Whether this block can be exported.
    /// </summary>
    /// <remarks>
    /// We wait for the stream to finish: half an answer is nothing anybody wants in a document,
    /// and waiting keeps us from searching for a text which still grows with every token. Only text
    /// can be completely exported; an image, for example, has no representation our formats could write.
    /// </remarks>
    private bool CanExport => this.Content is { InitialRemoteWait: false, IsStreaming: false } && this.Content.TryGetMarkdownText(out _);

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
    /// Whether the text of this block can be sent right now.
    /// </summary>
    /// <remarks>
    /// Like the export, the menu waits for the stream to finish: half an answer is nothing anybody wants
    /// to continue with. Sending changes nothing in this chat, so an answer written meanwhile for another
    /// block does not stand in the way.
    /// </remarks>
    private bool IsSendToEnabled => this.Content is ContentText { InitialRemoteWait: false, IsStreaming: false } text && !string.IsNullOrWhiteSpace(text.Text);

    /// <summary>
    /// Whether this block leaves AI Studio with the notice that AI generated it, when that is switched on.
    /// </summary>
    private bool GetsAIGeneratedContentDisclosure => this.Role is ChatRole.AI && this.AddsAIGeneratedContentDisclosure;

    /// <summary>
    /// Whether this block tells the user above the progress bar that the model is thinking.
    /// </summary>
    /// <remarks>
    /// Not while a tool runs: the status of the tools tells what happens then.
    /// </remarks>
    private bool ShowsThinkingStatus => this.Content is ContentText { IsThinking: true, ToolRuntimeStatus.IsRunning: false };

    /// <summary>
    /// What the user reads while the answer waits for its first words.
    /// </summary>
    /// <param name="text">The waiting answer.</param>
    private string GetWaitingText(ContentText text) => text.RuntimeImageDescriber is { } describer
        ? string.Format(T("The model '{0}' of the provider '{1}' describes the attached images for the AI..."), describer.Model, describer.InstanceName)
        : T("Processing the prompt...");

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
    /// The long results which the user can look at and export below this answer; none where nobody keeps their files.
    /// </summary>
    private IReadOnlyList<StoredCalculationResult> StoredResults => this.Role is ChatRole.AI && this.ResultStoreFunc is not null && this.Content is ContentText text ? text.FindStoredResults() : [];

    /// <summary>
    /// Shows a stored result of this answer.
    /// </summary>
    private async Task ShowStoredResultAsync(StoredCalculationResult result)
    {
        if (this.ResultStoreFunc?.Invoke() is { } store)
            await StoredResultDialog.OpenDialogAsync(this.DialogService, result, store);
    }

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
        return base.OnParametersSetAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await this.SyncMathRenderIfNeededAsync();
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
                hash.Add(text.SourcePassages.Count);

                // The instances, since whatever is new replaces the list, also when it concerns a source already in it:
                hash.Add(text.Sources);
                hash.Add(text.PromptInjections);
                hash.Add(this.SettingsManager.ConfigurationData.App.ShowPromptInjectionsBelowAnswers);
                hash.Add(text.ToolInvocations.Count);
                hash.Add(text.StoredResults.Count);
                hash.Add(text.Presentation?.Kind);
                hash.Add(text.Presentation?.GetDataHashCode() ?? 0);
                hash.Add(text.Charts.Count);
                foreach (var chart in text.Charts)
                    hash.Add(chart.Id);
                hash.Add(text.IsThinking);
                hash.Add(text.EarlyEnd);
                hash.Add(text.ToolRuntimeStatus.IsRunning);
                hash.Add(text.ToolRuntimeStatus.Message);
                hash.Add(text.ToolRuntimeStatus.Progress);
                hash.Add(text.RuntimeImageDescriber);

                // The instance, not only whether there is one: a call may wait right after the one before.
                hash.Add(text.PendingToolApproval);
                hash.Add(text.PendingToolApproval?.IsAnswered);
                hash.Add(this.showToolTrace);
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
    
    private string CardClasses => $"my-2 rounded-lg {this.Class}";

    private bool HasToolTrace => this.Role is ChatRole.AI && this.GetToolInvocations().Count > 0;

    private static Color GetTraceColor(ToolInvocationTraceStatus status) => status switch
    {
        ToolInvocationTraceStatus.SUCCESS => Color.Success,
        ToolInvocationTraceStatus.ERROR => Color.Error,
        ToolInvocationTraceStatus.BLOCKED => Color.Warning,
        ToolInvocationTraceStatus.DECLINED => Color.Error,
        _ => Color.Default,
    };

    private string GetTraceStatusText(ToolInvocationTrace trace) => trace.Status switch
    {
        ToolInvocationTraceStatus.SUCCESS => this.T("Executed"),
        ToolInvocationTraceStatus.ERROR => this.T("Failed"),
        ToolInvocationTraceStatus.BLOCKED => this.T("Blocked"),
        ToolInvocationTraceStatus.DECLINED => this.T("Declined"),
        _ => this.T("Unknown"),
    };

    private IReadOnlyList<ToolInvocationTrace> GetToolInvocations() => this.Content is ContentText textContent
        ? textContent.ToolInvocations.OrderBy(x => x.Order).ToList()
        : [];

    /// <summary>
    /// The margin of the confirmation of a tool call, which keeps its distance to whatever stands above it.
    /// </summary>
    /// <remarks>
    /// Above it stands the answer so far or a notice about the calls the user already confirmed, see
    /// ToolApprovalNotices. Without either, it is the first thing in the answer and needs no margin.
    /// </remarks>
    /// <param name="textContent">The answer which waits for the confirmation.</param>
    private static string GetToolCallApprovalClass(ContentText textContent) => string.IsNullOrWhiteSpace(textContent.Text) && ToolApprovalNoticeBuilder.Build(textContent.ToolInvocations).Count == 0
        ? string.Empty
        : "mt-4";

    private string GetToolTraceTooltip()
    {
        var invocations = this.GetToolInvocations();
        return invocations.Count switch
        {
            0 => this.T("No tool calls"),
            1 => string.Format(this.T("Show tool call for {0}"), invocations[0].ToolName),
            _ => string.Format(this.T("Show {0} tool calls"), invocations.Count),
        };
    }

    private void ToggleToolTrace() => this.showToolTrace = !this.showToolTrace;

    private bool IsToolInvocationExpanded(int order) => this.expandedToolInvocations.Contains(order);

    private void ToggleToolInvocation(int order)
    {
        if (!this.expandedToolInvocations.Add(order))
            this.expandedToolInvocations.Remove(order);
    }

    private string GetToolInvocationResult(ToolInvocationTrace invocation) => string.IsNullOrWhiteSpace(invocation.Result)
        ? this.T("No result")
        : invocation.Result;

    /// <summary>
    /// Cuts the text of an answer which still streams into its raw text and its charts, in their order.
    /// </summary>
    /// <remarks>
    /// While an answer streams, the chat shows its text as it is, not as Markdown: half a table or half a code
    /// block would jump around with every chunk. A chart is different, since it always arrives whole, its anchor,
    /// table, and data in one chunk, see ToolCallingLoop. The chat therefore shows it right away, in place of its
    /// table, and the user does not wait for the end of the answer to see it. Without charts, the text stays one
    /// part, and no render plan is built while streaming.<br/><br/>
    /// An answer has no part as long as there is nothing to read, e.g., while a tool call waits for confirmation, or
    /// while it holds only a note which the model wrote itself: an empty paragraph would only leave a gap above it.
    /// </remarks>
    private IReadOnlyList<StreamingPart> GetStreamingParts(ContentText text)
    {
        if (text.Charts.Count == 0)
            return WholeText(text.Text.RemoveTextNotMeantForUser());

        var plan = this.GetMarkdownRenderPlan(text.Text);
        var parts = new List<StreamingPart>();
        var position = 0;
        foreach (var segment in plan.Segments)
        {
            if (segment.Type is not MarkdownRenderSegmentType.CHART)
                continue;

            var chart = text.FindChart(segment.ChartId);
            if (chart is null)
                continue;

            AddText(plan.Source[position..segment.FileStart]);
            parts.Add(new(null, chart, segment.GetContent(plan.Source)));
            position = segment.Start + segment.Length;
        }

        // An answer whose charts the planner did not find, e.g., inside a code block, keeps its raw text:
        if (parts.Count == 0)
            return WholeText(text.Text.RemoveTextNotMeantOutsideTheChat());

        AddText(plan.Source[position..]);
        return parts;

        IReadOnlyList<StreamingPart> WholeText(string visibleText) => string.IsNullOrWhiteSpace(visibleText) ? [] : [new(visibleText, null)];

        void AddText(string part)
        {
            var trimmed = ChatChartMarkdown.WithoutAnchors(part).Trim('\r', '\n');
            if (!string.IsNullOrWhiteSpace(trimmed))
                parts.Add(new(trimmed, null));
        }
    }

    /// <summary>
    /// A part of an answer which still streams: either raw text, or a chart together with the table of its data.
    /// </summary>
    private readonly record struct StreamingPart(string? Text, ChatChart? Chart, string Table = "");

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
        // An answer is complete shortly before it is rendered as such. Until then, there is no container, and the
        // browser would get an empty reference. The render which follows brings the container and gets here again.
        //
        if (string.IsNullOrEmpty(this.mathContentContainer.Id))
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

    /// <summary>
    /// Describes the parts of a text which may hold a formula for MathJax, so that the script runs again once one of them changes.
    /// </summary>
    /// <remarks>
    /// A part of Markdown counts as soon as it has the marker of a formula, a dollar sign. That may be a price as well: the
    /// script finds no formula then and does nothing, which costs less than parsing the text a second time here.
    /// </remarks>
    private static string CreateMathRenderSignature(MarkdownRenderPlan renderPlan)
    {
        var hash = new HashCode();
        var mathSegmentCount = 0;

        foreach (var segment in renderPlan.Segments)
        {
            var content = segment.GetContent(renderPlan.Source);
            if (segment.Type is not MarkdownRenderSegmentType.MATH_BLOCK && !content.Contains('$'))
                continue;

            mathSegmentCount++;
            hash.Add(segment.Start);
            hash.Add(segment.Length);
            hash.Add(content.GetHashCode(StringComparison.Ordinal));
        }

        return mathSegmentCount == 0
            ? string.Empty
            : $"{mathSegmentCount}:{hash.ToHashCode()}";
    }

    private async Task RemoveBlock()
    {
        if (this.RemoveBlockFunc is null || !this.BlockActionsEnabled())
            return;
        
        var remove = await this.DialogService.ShowMessageBoxAsync(
            T("Remove Message"),
            TA("Do you really want to remove this message?"),
            T("Yes, remove it"),
            T("No, keep it"));
        
        if (remove.HasValue && remove.Value)
            await this.RemoveBlockFunc(this.Content);
    }

    private async Task SendTo(Tools.Components destination)
    {
        if (this.SendToFunc is null || !this.IsSendToEnabled)
            return;

        await this.SendToFunc(this.Content, destination);
    }
    
    /// <summary>
    /// The ID of the provider which the chat or assistant of this block uses right now, or null when there is none, or when the user must not learn it.
    /// </summary>
    private string? GetChatProviderId() => this.ExportSourceFunc?.Invoke().ProviderId;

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
        
        var regenerate = await this.DialogService.ShowMessageBoxAsync(
            T("Regenerate Message"),
            TA("Do you really want to regenerate this message?"),
            T("Yes, regenerate it"),
            T("No, keep it"));
        
        if (regenerate.HasValue && regenerate.Value)
            await this.RegenerateFunc(this.Content);
    }

    private async Task RollbackBlock()
    {
        if (this.RollbackFunc is null || this.Role is not ChatRole.AI || !this.BlockActionsEnabled())
            return;

        var rollback = await this.DialogService.ShowMessageBoxAsync(
            T("Roll Back Chat"),
            TA("Do you really want to roll back this chat to this AI response? All later messages and their attachments will be permanently removed."),
            T("Yes, roll back the chat"),
            T("No, keep it"));

        if (rollback.HasValue && rollback.Value)
            await this.RollbackFunc(this.Content);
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
        
        var edit = await this.DialogService.ShowMessageBoxAsync(
            T("Edit Message"),
            TA("Do you really want to edit this message? In order to edit this message, the AI response will be deleted."),
            T("Yes, remove the AI response and edit it"),
            T("No, keep it"));
        
        if (edit.HasValue && edit.Value)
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

    /// <summary>
    /// Whether the sources of this block stand below the answer, where the counter can take the reader.
    /// </summary>
    /// <remarks>
    /// The same condition the block itself renders the list under. While an answer is still coming
    /// in, its sources may already be known, but there is nothing on the page yet to scroll to --
    /// so the counter says it cannot do anything rather than doing nothing when clicked.
    /// </remarks>
    private bool HasSourcesToShow => this.Content is { InitialRemoteWait: false, IsStreaming: false, Sources.Count: > 0 };

    /// <summary>
    /// Takes the reader from the source counter down to the sources themselves.
    /// </summary>
    private async Task ShowSources()
    {
        if (this.sourcesList is not null)
            await this.sourcesList.ScrollIntoViewAsync();
    }

    protected override async ValueTask DisposeResourcesAsync()
    {
        if (this.isDisposed)
            return;

        this.isDisposed = true;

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