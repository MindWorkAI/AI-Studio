using AIStudio.Chat;
using AIStudio.Dialogs;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.Imports;
using AIStudio.Tools.Media;
using AIStudio.Tools.PluginSystem;
using AIStudio.Tools.Rust;
using AIStudio.Tools.Services;
using AIStudio.Tools.Validation;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Components;

using DialogOptions = Dialogs.DialogOptions;

public partial class AttachDocuments : MSGComponentBase
{
    private readonly ImportOwner fallbackImportOwner = new(ImportOwnerKind.CHAT, $"attachments:{Guid.NewGuid():N}");

    [CascadingParameter]
    private ImportOwner? ImportOwner { get; set; }

    private static string TB(string fallbackEN) => I18N.I.T(fallbackEN, typeof(AttachDocuments).Namespace, nameof(AttachDocuments));

    [Parameter]
    public string Name { get; set; } = string.Empty;

    [Parameter]
    public HashSet<FileAttachment> DocumentPaths { get; set; } = [];

    [Parameter]
    public EventCallback<HashSet<FileAttachment>> DocumentPathsChanged { get; set; }

    [Parameter]
    public Func<HashSet<FileAttachment>, Task> OnChange { get; set; } = _ => Task.CompletedTask;

    /// <summary>
    /// Takes the audio and video files the user dropped or chose, for an owner which transcribes them itself.
    /// </summary>
    /// <remarks>
    /// Without it, this control transcribes them, after asking the user, and attaches their transcripts. With it, the
    /// files go to the owner as they arrived, once their format passed AllowedFileTypes: the owner checks the
    /// transcription provider against rules of its own, asks the user, and keeps the transcripts where it wants them,
    /// as the BeyondFacts Lab does.
    /// </remarks>
    [Parameter]
    public EventCallback<IReadOnlyList<string>> OnMediaFiles { get; set; }

    /// <summary>
    /// Makes this component the default target of its area, meaning of its page, assistant, or
    /// dialog: it then also takes the drops which land anywhere in that area without hitting a zone
    /// of their own.
    /// </summary>
    /// <remarks>
    /// Only one zone per area can hold that role, and if several ask for it, the first one in the
    /// markup gets it.
    /// </remarks>
    [Parameter]
    public bool CatchAllDocuments { get; set; }

    [Parameter]
    public bool UseSmallForm { get; set; }

    /// <summary>Whether this control renders its own media status.</summary>
    [Parameter]
    public bool ShowMediaStatus { get; set; } = true;

    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>
    /// When true, the user cannot attach an image which the AI would learn nothing about, see
    /// AttachedImageService.Check. Default is true. Set it to false for places where nobody knows yet
    /// which model gets the image, e.g., while the user prepares a template, or where the image serves
    /// more than the AI, e.g., as a picture for a slide.
    /// </summary>
    [Parameter]
    public bool ValidateMediaFileTypes { get; set; } = true;

    /// <summary>
    /// The provider which gets the attachments.
    /// </summary>
    [Parameter]
    public AIStudio.Settings.Provider? Provider { get; set; }

    /// <summary>
    /// What the chat or the assistant demands of a provider which sees its content. A model which describes an image has
    /// to meet it as well.
    /// </summary>
    [Parameter]
    public ChatRestrictions Restrictions { get; set; } = ChatRestrictions.NONE;

    /// <summary>
    /// Whether nobody may learn which model answers, so that nothing here names the one which describes the images, see
    /// AttachedImageCheck.HidesDescribingModel.
    /// </summary>
    [Parameter]
    public bool HidesModelIdentity { get; set; }

    /// <summary>
    /// Gets or sets the optional picker and drop filter applied before standard attachment validation.
    /// </summary>
    [Parameter]
    public FileTypeFilter[]? AllowedFileTypes { get; set; }

    /// <summary>Optional persisted chat that can own transcript files immediately.</summary>
    [Parameter]
    public ChatThread? OwnerChat { get; set; }

    /// <summary>Creates and persists a draft owner after media import confirmation.</summary>
    [Parameter]
    public Func<string, Task<ChatThread?>> EnsureOwnerChatAsync { get; set; } = _ => Task.FromResult<ChatThread?>(null);

    /// <summary>
    /// Keeps what the preview read of an attached document, so that sending it does not read the file again.
    /// </summary>
    /// <remarks>
    /// Only the chat hands one over, cf. DocumentCheckDialog.KeepReadText. Elsewhere, e.g., in the
    /// assistants, the documents are read for every run anyway.
    /// </remarks>
    [Parameter]
    public Func<FileAttachment, string, FileVersion, Task>? KeepPreviewedText { get; set; }

    /// <summary>
    /// Takes the folders the user dropped, which cannot be attached, e.g., for the file search of a chat.
    /// </summary>
    /// <remarks>
    /// Without it, a dropped folder is refused with a message of its own, see FoldersRefusedHint.
    /// </remarks>
    [Parameter]
    public EventCallback<IReadOnlyList<string>> FoldersDropped { get; set; }

    /// <summary>
    /// A sentence which follows the message about refused folders, e.g., how the user can make use of them instead.
    /// </summary>
    [Parameter]
    public string FoldersRefusedHint { get; set; } = string.Empty;

    [Inject]
    private ILogger<AttachDocuments> Logger { get; set; } = null!;

    [Inject]
    private RustService RustService { get; init; } = null!;

    [Inject]
    private IDialogService DialogService { get; init; } = null!;

    [Inject]
    private PandocAvailabilityService PandocAvailabilityService { get; init; } = null!;

    [Inject]
    private MediaTranscriptionService MediaTranscriptionService { get; init; } = null!;

    [Inject]
    private AttachedImageService AttachedImageService { get; init; } = null!;

    private const Placement TOOLBAR_TOOLTIP_PLACEMENT = Placement.Top;
    private static readonly string DROP_FILES_HERE_TEXT = TB("Drop files here to attach them.");

    /// <summary>
    /// What the field says while a path hovers over it: it names folders as well when somebody takes them, see FoldersDropped.
    /// </summary>
    private string DropFieldText => this.FoldersDropped.HasDelegate
        ? T("Drop files here to attach them, or folders in which the AI may work with files.")
        : DROP_FILES_HERE_TEXT;

    private bool isFileDialogOpen;
    private ImportOwner EffectiveImportOwner => this.OwnerChat is not null
        ? Tools.Imports.ImportOwner.ForChat(this.OwnerChat.ChatId)
        : this.ImportOwner ?? this.fallbackImportOwner;

    private ImportTarget EffectiveImportTarget => new(this.EffectiveImportOwner, string.IsNullOrWhiteSpace(this.Name) ? "attachments" : this.Name);

    private bool IsUnavailable => this.Disabled || this.isFileDialogOpen || this.MediaTranscriptionService.IsBusy(this.EffectiveImportOwner);

    #region Overrides of MSGComponentBase

    protected override async Task OnInitializedAsync()
    {
        this.MediaTranscriptionService.StateChanged += this.OnMediaImportStateChanged;
        this.ApplyFilters([], []);

        await base.OnInitializedAsync();
    }

    /// <summary>Rehydrates results after the component is assigned another chat or target.</summary>
    protected override async Task OnParametersSetAsync()
    {
        await base.OnParametersSetAsync();
        await this.SyncCompletedMediaAttachmentsAsync();
    }

    /// <summary>Refreshes disabled controls when the shared import lane changes.</summary>
    private void OnMediaImportStateChanged(ImportOwner owner)
    {
        if (owner == this.EffectiveImportOwner)
            this.InvokeAsync(async () =>
            {
                await this.SyncCompletedMediaAttachmentsAsync();
                await this.ConsumeStandaloneMediaOutcomeAsync();
                this.StateHasChanged();
            }).Observe($"{nameof(AttachDocuments)}: syncing media attachments");
    }

    /// <summary>Consumes outcomes for dialog-local controls that have no chat or assistant owner surface.</summary>
    private async Task ConsumeStandaloneMediaOutcomeAsync()
    {
        if (this.ImportOwner is not null || this.OwnerChat is not null)
            return;

        var outcome = this.MediaTranscriptionService.TryConsumeOutcome(this.EffectiveImportOwner);
        if (outcome is null)
            return;

        if (outcome.Failures.Count > 0)
        {
            var message = string.Join('\n',outcome.Failures.Select(failure => $"{failure.FileName}: {failure.UserMessage}"));
            await this.MessageBus.SendError(new(AppIcons.VOICE_TRANSCRIPTION, message));
        }
        else if (outcome.Status is MediaImportStatus.FAILED)
        {
            await this.MessageBus.SendError(new(AppIcons.VOICE_TRANSCRIPTION, this.T("The media file could not be transcribed.")));
        }

        if (outcome.Warnings.Count > 0)
        {
            var message = string.Join('\n',outcome.Warnings.Select(warning => $"{warning.FileName}: {warning.UserMessage}"));
            await this.MessageBus.SendWarning(new(AppIcons.VOICE_TRANSCRIPTION, message));
        }

        if (outcome.Status is MediaImportStatus.CANCELLED)
        {
            await this.MessageBus.SendWarning(new(AppIcons.VOICE_TRANSCRIPTION, this.T("The media transcription was canceled.")));
        }
    }

    /// <summary>Reattaches completed owner results after progress updates or navigation.</summary>
    private async Task SyncCompletedMediaAttachmentsAsync()
    {
        var delivery = this.MediaTranscriptionService.GetPendingDelivery(this.EffectiveImportTarget);
        // Owners that persist their own sources have already taken the media over when the batch
        // started, so re-adding the delivered transcripts here would duplicate them.
        var completed = this.EffectiveImportOwner.Kind.PersistsOwnSources
            ? Array.Empty<FileAttachment>()
            : delivery?.Attachments ?? [];
        var pending = this.OwnerChat?.Draft.ManagedAttachments ?? [];
        var changed = false;

        foreach (var attachment in completed.Concat(pending))
            changed |= this.DocumentPaths.Add(attachment);

        var ownerPendingChanged = this.OwnerChat?.Draft.AddAttachments(completed.OfType<ManagedTranscriptAttachment>()) ?? false;
        if (changed || ownerPendingChanged)
        {
            await this.DocumentPathsChanged.InvokeAsync(this.DocumentPaths);
            await this.OnChange(this.DocumentPaths);
        }

        if (delivery is not null)
            this.MediaTranscriptionService.AcknowledgeDelivery(delivery);
    }

    /// <summary>Unsubscribes from the singleton media service.</summary>
    protected override void DisposeResources()
    {
        this.MediaTranscriptionService.StateChanged -= this.OnMediaImportStateChanged;
        base.DisposeResources();
    }

    #endregion

    /// <summary>
    /// Attaches what the user dropped on the zone of this component.
    /// </summary>
    /// <param name="paths">The dropped paths, in the order the runtime delivered them.</param>
    private async Task PathsDropped(List<string> paths) => await this.AttachDroppedPathsAsync(paths);

    /// <summary>
    /// Attaches dropped paths and reports which files it made of them.
    /// </summary>
    /// <remarks>
    /// This is what the attachment dialogs call while they are open: a drop lands in the dialog the
    /// user is looking at, yet only this component knows how to turn a path into an attachment. The
    /// answer is what lets those dialogs show the result, see PathsDropped for our own zone.
    /// </remarks>
    /// <param name="paths">The dropped paths, in the order the runtime delivered them.</param>
    /// <returns>The files this call attached, in the order they were dropped.</returns>
    private async Task<IReadOnlyList<FileAttachment>> AttachDroppedPathsAsync(List<string> paths)
    {
        var attached = await this.AddFileBatchAsync(paths);
        await this.DocumentPathsChanged.InvokeAsync(this.DocumentPaths);
        await this.OnChange(this.DocumentPaths);

        //
        // A dialog reaches us through a delegate rather than through an event callback, so nothing
        // renders this component afterwards. Without this, the number on the badge would stay at its
        // old value until something else happens to render us.
        //
        this.StateHasChanged();
        return attached;
    }

    private async Task AddFilesManually()
    {
        if (this.IsUnavailable)
            return;

        this.isFileDialogOpen = true;
        try
        {
            var selectFiles = await this.RustService.SelectFiles(T("Select files to attach"), this.AllowedFileTypes);
            if (selectFiles.UserCancelled)
                return;

            await this.AddFileBatchAsync(selectFiles.SelectedFilePaths);
            await this.DocumentPathsChanged.InvokeAsync(this.DocumentPaths);
            await this.OnChange(this.DocumentPaths);
        }
        finally
        {
            this.isFileDialogOpen = false;
        }
    }

    private async Task OpenAttachmentsDialog()
    {
        if (this.IsUnavailable)
            return;

        var previousAttachments = this.DocumentPaths.ToHashSet();
        this.DocumentPaths = await ReviewAttachmentsDialog.OpenDialogAsync(this.DialogService, this.DocumentPaths, this.AttachDroppedPathsAsync, () => this.IsUnavailable, this.KeepPreviewedText, imageCheck: this.CheckImages());
        var removedAttachments = previousAttachments.Except(this.DocumentPaths).ToList();
        foreach (var removedAttachment in removedAttachments)
            ManagedAttachment.TryDeleteOwnedFile(removedAttachment, this.OwnerChat?.ChatId);

        this.RemoveFromOwnerDraft(removedAttachments);

        //
        // Said out loud, like every other path in this file. Removing a file in the dialog changed
        // the attachments while whoever owns them heard nothing about it -- the chat then kept
        // showing what the message no longer carries.
        //
        await this.DocumentPathsChanged.InvokeAsync(this.DocumentPaths);
        await this.OnChange(this.DocumentPaths);
    }

    private async Task ClearAllFiles()
    {
        if (this.IsUnavailable)
            return;

        var removedAttachments = this.DocumentPaths.ToList();
        foreach (var attachment in removedAttachments)
            ManagedAttachment.TryDeleteOwnedFile(attachment, this.OwnerChat?.ChatId);

        this.DocumentPaths.Clear();
        this.RemoveFromOwnerDraft(removedAttachments);
        await this.DocumentPathsChanged.InvokeAsync(this.DocumentPaths);
        await this.OnChange(this.DocumentPaths);
    }

    private async Task RemoveDocument(FileAttachment fileAttachment)
    {
        if (this.IsUnavailable)
            return;

        this.DocumentPaths.Remove(fileAttachment);
        ManagedAttachment.TryDeleteOwnedFile(fileAttachment, this.OwnerChat?.ChatId);
        this.RemoveFromOwnerDraft([fileAttachment]);

        await this.DocumentPathsChanged.InvokeAsync(this.DocumentPaths);
        await this.OnChange(this.DocumentPaths);
    }

    /// <summary>
    /// Removes the attachments the user took out of the composer from the draft of the owner chat.
    /// </summary>
    /// <remarks>
    /// Only what the user removed leaves the draft. The media transcription service hands a finished
    /// transcript to the draft before the composer shows it, so aligning the draft with the composer
    /// would drop such a transcript, and its file would stay behind without an owner.
    /// </remarks>
    /// <param name="removedAttachments">The attachments the user removed.</param>
    private void RemoveFromOwnerDraft(IEnumerable<FileAttachment> removedAttachments) => this.OwnerChat?.Draft.RemoveAttachments(removedAttachments);

    /// <summary>
    /// Validates the given paths and attaches every file which passes.
    /// </summary>
    /// <param name="paths">The paths to attach, in the order they arrived.</param>
    /// <returns>
    /// The files this call attached, in the order they arrived. Media files are never among them:
    /// they go to the transcription service and become attachments only once their transcript is
    /// ready, which is long after this call has returned, or they go to OnMediaFiles.
    /// </returns>
    private async Task<IReadOnlyList<FileAttachment>> AddFileBatchAsync(IEnumerable<string> paths)
    {
        var attached = new List<FileAttachment>();
        var pathList = paths.ToList();

        //
        // A folder is no file, so it never becomes an attachment. Before, a dropped folder ended up
        // among the files which could not be accessed, with a message which sent the user to the file
        // chooser, which cannot choose folders either:
        //
        var folderPaths = pathList.Where(Directory.Exists).ToList();
        if (folderPaths.Count > 0)
        {
            pathList.RemoveAll(path => folderPaths.Contains(path, StringComparer.Ordinal));
            if (this.FoldersDropped.HasDelegate)
                await this.FoldersDropped.InvokeAsync(folderPaths);
            else
                await this.MessageBus.SendWarning(new(AppIcons.WARNING, string.IsNullOrWhiteSpace(this.FoldersRefusedHint)
                    ? this.TA("Folders cannot be attached. Please drop files instead.")
                    : $"{this.T("Folders cannot be attached.")} {this.FoldersRefusedHint}"));
        }

        if (this.AllowedFileTypes is { Length: > 0 })
        {
            var rejectedPaths = pathList.Where(path => !FileTypes.IsAllowedPath(path, this.AllowedFileTypes)).ToArray();
            pathList.RemoveAll(path => rejectedPaths.Contains(path, StringComparer.Ordinal));
            if (rejectedPaths.Length > 0)
                await this.MessageBus.SendWarning(new(AppIcons.WARNING, this.T("Some files do not use an allowed format and were not attached.")));
        }

        var inaccessiblePaths = pathList.Where(path => !File.Exists(path)).ToList();
        if (inaccessiblePaths.Count > 0)
        {
            this.Logger.LogWarning("Could not access {Count} dropped or selected file(s): {Paths}", inaccessiblePaths.Count, string.Join(", ", inaccessiblePaths));
            await this.MessageBus.SendWarning(new(
                AppIcons.WARNING,
                this.TA("Some files could not be accessed. Please select them with the file chooser instead.")));
        }

        var existingPaths = pathList.Except(inaccessiblePaths).ToList();
        var mediaPaths = existingPaths.Where(IsTranscribableMedia).ToList();
        var regularPaths = existingPaths.Except(mediaPaths).ToList();

        //
        // Only the formats we convert with Pandoc depend on a Pandoc installation. Everything
        // else, PDFs in particular, is read by the Rust runtime itself, so those files must stay
        // attachable without Pandoc.
        //
        var canAddPandocFiles = true;
        if (regularPaths.Any(FileTypes.RequiresPandoc))
        {
            var pandocState = await this.PandocAvailabilityService.EnsureAvailabilityAsync(
                showSuccessMessage: false,
                showDialog: true);
            canAddPandocFiles = pandocState.IsAvailable;
        }

        var imageCheck = this.ValidateMediaFileTypes ? this.CheckImages() : null;
        foreach (var path in regularPaths)
        {
            if (!canAddPandocFiles && FileTypes.RequiresPandoc(path))
            {
                this.Logger.LogWarning("The file '{Path}' needs Pandoc and was not attached.", path);
                continue;
            }

            if (!await FileExtensionValidation.IsExtensionValidWithNotifyAsync(FileExtensionValidation.UseCase.ATTACHING_CONTENT, path, imageCheck))
                continue;

            //
            // This counts as attached even when the set already held the file: the user just
            // dropped it, and whoever asked us wants to hear about the file they aimed at, not
            // about whether it happened to be new to us.
            //
            var attachment = FileAttachment.FromPath(path);
            this.DocumentPaths.AttachInPlaceOfSameFile(attachment);
            attached.Add(attachment);
        }

        if (mediaPaths.Count is 0)
            return attached;

        if (this.OnMediaFiles.HasDelegate)
        {
            await this.OnMediaFiles.InvokeAsync(mediaPaths);
            return attached;
        }

        if (string.IsNullOrWhiteSpace(this.SettingsManager.ConfigurationData.App.UseTranscriptionProvider))
        {
            await this.MessageBus.SendWarning(new(
                AppIcons.VOICE_TRANSCRIPTION,
                this.TA("Media files require a configured transcription provider. Configure one in the transcription settings.")));
            return attached;
        }

        var names = string.Join('\n', mediaPaths.Select(path => $"- {Markdown.EscapeInlineText(Path.GetFileName(path))}"));
        var message = this.T("The selected audio and video files will be prepared locally. Their audio will then be uploaded to the configured transcription provider.");
        var dialogParameters = new DialogParameters<ConfirmDialog>
        {
            {
                x => x.MarkdownBody,
                $"""
                 {message}

                 {names}
                 """
            },
        };

        var dialogReference = await this.DialogService.ShowAsync<ConfirmDialog>(
            this.T("Transcribe media files"),
            dialogParameters,
            DialogOptions.BLOCKING_FULLSCREEN);

        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return attached;

        if (this.OwnerChat is null)
            this.OwnerChat = await this.EnsureOwnerChatAsync(mediaPaths[0]);

        // Owners that persist their own sources show the file right away and keep it next to the
        // stored document, instead of waiting for the transcription to be delivered back.
        if (this.EffectiveImportOwner.Kind.PersistsOwnSources)
        {
            foreach (var mediaPath in mediaPaths)
                this.DocumentPaths.Add(FileAttachment.FromPath(mediaPath));
            
            await this.DocumentPathsChanged.InvokeAsync(this.DocumentPaths);
            await this.OnChange(this.DocumentPaths);
        }

        this.MediaTranscriptionService.TryStartAttachmentBatch(mediaPaths, this.EffectiveImportTarget, this.OwnerChat);
        return attached;
    }

    /// <summary>
    /// Tells what the AI gets of the attached images.
    /// </summary>
    /// <remarks>
    /// The provider was selected for its place, so its confidence covers the minimum of that place, and no component is
    /// needed here.
    /// </remarks>
    /// <returns>The check, or null where nobody knows yet, see ValidateMediaFileTypes.</returns>
    private AttachedImageCheck? CheckImages() => this.ValidateMediaFileTypes || this.Provider is not null
        ? this.AttachedImageService.Check(this.Provider ?? AIStudio.Settings.Provider.NONE, this.Restrictions, Tools.Components.NONE) with { HidesDescribingModel = this.HidesModelIdentity }
        : null;

    private static bool IsTranscribableMedia(string path) => FileTypes.IsAllowedPath(path, FileTypes.AUDIO) || FileTypes.IsAllowedPath(path, FileTypes.VIDEO);

    /// <summary>
    /// The user might want to check what we actually extract from his file and therefore give the LLM as an input.
    /// </summary>
    /// <param name="fileAttachment">The file to check.</param>
    private async Task InvestigateFile(FileAttachment fileAttachment)
    {
        var dialogParameters = new DialogParameters<DocumentCheckDialog>
        {
            { x => x.Document, fileAttachment },
            { x => x.AttachPaths, this.AttachDroppedPathsAsync },
            { x => x.IsAttachingUnavailable, () => this.IsUnavailable },
            { x => x.KeepReadText, this.KeepPreviewedText },
            { x => x.ImageCheck, this.CheckImages() },
        };

        await this.DialogService.ShowAsync<DocumentCheckDialog>(T("Document Preview"), dialogParameters, DialogOptions.FULLSCREEN);
    }
}