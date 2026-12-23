using AIStudio.Chat;
using AIStudio.Components;
using AIStudio.Settings;
using AIStudio.Tools.ImageDescriptions;
using AIStudio.Tools.PluginSystem;

using Microsoft.AspNetCore.Components;

namespace AIStudio.Dialogs;

public partial class ReviewAttachmentsDialog : MSGComponentBase
{
    private new static string TA(string fallbackEN) => I18N.I.TA(fallbackEN, typeof(ReviewAttachmentsDialog).Namespace, nameof(ReviewAttachmentsDialog));

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = null!;
    
    [Parameter]
    public HashSet<FileAttachment> DocumentPaths { get; set; } = new();

    /// <summary>
    /// Attaches the files the user drops onto this dialog, and answers which of them it attached.
    /// </summary>
    /// <remarks>
    /// Null when this dialog only shows attachments, which is the case for a message that was
    /// already sent: there is nothing left to attach to. Without this, the dialog behaves as it
    /// always did and swallows every drop.
    /// </remarks>
    [Parameter]
    public Func<List<string>, Task<IReadOnlyList<FileAttachment>>>? AttachPaths { get; set; }

    /// <summary>
    /// Decides, at the moment a drop arrives, whether attaching is possible right now.
    /// </summary>
    /// <remarks>
    /// Asked rather than passed as a value, because the answer changes while this dialog is open:
    /// dropping a media file here starts a transcription, and nothing else may be attached until
    /// that one is through.
    /// </remarks>
    [Parameter]
    public Func<bool>? IsAttachingUnavailable { get; set; }

    /// <summary>
    /// Keeps what the preview reads of an attachment, so that sending it does not read the file again, cf. DocumentCheckDialog.KeepReadText.
    /// </summary>
    /// <remarks>
    /// Null for a message which was already sent, and wherever nothing is sent later.
    /// </remarks>
    [Parameter]
    public Func<FileAttachment, string, FileVersion, Task>? KeepReadText { get; set; }

    /// <summary>
    /// Whether the user may remove attachments here.
    /// </summary>
    /// <remarks>
    /// False when this dialog gathers the attachments of several messages at once: a removal would
    /// reach into a message that was already sent, and nothing here could tell which one.
    /// </remarks>
    [Parameter]
    public bool CanRemove { get; set; } = true;

    /// <summary>
    /// What the AI gets of the images of a message which is still being written; null for messages which were sent.
    /// </summary>
    [Parameter]
    public AttachedImageCheck? ImageCheck { get; set; }

    [Inject]
    private IDialogService DialogService { get; set; } = null!;

    private void Close() => this.MudDialog.Close(DialogResult.Ok(this.DocumentPaths));

    /// <summary>Whether this dialog takes files at all, which decides what it says and shows.</summary>
    private bool CanAttach => this.AttachPaths is not null;

    private bool IsZoneDisabled() => this.IsAttachingUnavailable?.Invoke() ?? false;

    /// <summary>
    /// Binds the drop zone only when there is something to attach to. An area which reports a
    /// delegate claims the role of its own default target, and claiming it without being able to
    /// use it would swallow drops with no reason the user could see.
    /// </summary>
    private EventCallback<List<string>> DropCallback => this.AttachPaths is null
        ? default
        : EventCallback.Factory.Create<List<string>>(this, this.PathsDropped);

    /// <summary>
    /// Marks the list of attachments while a file hovers over this dialog, so it is visible where
    /// the file would land. The frame keeps its width in both states; only its color changes, or
    /// the list would jump by a few pixels with every drag.
    /// </summary>
    /// <param name="isDropTarget">Whether this dialog is the target of the drop being aimed right now.</param>
    private string AttachmentListClass(bool isDropTarget)
    {
        if (!this.CanAttach)
            return "pa-2";

        return isDropTarget && !this.IsZoneDisabled()
            ? "border-dashed border-2 rounded-lg pa-2 mud-border-primary"
            : "border-dashed border-2 rounded-lg pa-2 mud-border-lines-default";
    }

    /// <summary>
    /// The attachments, sorted by their group and, within it, by their file name, the latest version of a file first.
    /// </summary>
    /// <remarks>
    /// The list below starts a new heading whenever the group changes from one attachment to the
    /// next, which names every group exactly once -- but only as long as the attachments of a
    /// group arrive together. The set behind them keeps no order of its own to guarantee that:
    /// removing one attachment already scrambles it, and one attached while this dialog is open
    /// lands at its end, giving its group a second heading further down. Sorting here is what that
    /// list assumes anyway. The folders of the user come first, then those of AI Studio, see AppFileLocation.
    /// </remarks>
    private IEnumerable<FileAttachment> OrderedAttachments => this.DocumentPaths
        .OrderBy(LocationOf)
        .ThenBy(GroupOf, StringComparer.OrdinalIgnoreCase)
        .ThenBy(attachment => attachment.FileName, StringComparer.OrdinalIgnoreCase)
        .ThenByDescending(attachment => attachment.Version?.LastWriteUtc);

    /// <summary>Tells where the file of an attachment lies.</summary>
    /// <param name="attachment">The attachment.</param>
    /// <returns>The location.</returns>
    private static AppFileLocation LocationOf(FileAttachment attachment) => AppFileLocation.Of(attachment.FilePath, SettingsManager.DataDirectory);

    /// <summary>
    /// The group under whose heading an attachment stands: the folder of a file of the user, or the location of a file
    /// AI Studio keeps.
    /// </summary>
    /// <remarks>
    /// The files AI Studio keeps lie in folders of their own, such as one for each transcript waiting in the temporary
    /// folder, which only their location tells apart for the user. One heading for each location is what the user
    /// can read.
    /// </remarks>
    /// <param name="attachment">The attachment.</param>
    /// <returns>The group.</returns>
    private static string GroupOf(FileAttachment attachment) => LocationOf(attachment) is var location && location is AppFileLocation.OUTSIDE_DATA_DIRECTORY
        ? Path.GetDirectoryName(attachment.FilePath) ?? string.Empty
        : location.ToString();

    /// <summary>
    /// The paths which the list holds more than once, i.e., the files which were sent in several versions.
    /// </summary>
    /// <remarks>
    /// Only the overview of all files of a chat holds a file more than once, see
    /// ChatThread.CollectSentFileAttachments: the draft and a single message hold each file once, see
    /// SetFileAttachmentExtensions.AttachInPlaceOfSameFile. The other uses of this dialog therefore
    /// stay as they were. Asked once for each rendering, not once for each attachment.
    /// </remarks>
    private IReadOnlySet<string> PathsWithSeveralVersions => this.DocumentPaths
        .GroupBy(attachment => attachment.FilePath)
        .Where(group => group.Count() > 1)
        .Select(group => group.Key)
        .ToHashSet();

    /// <summary>
    /// Says where an attachment came from, for its tooltip.
    /// </summary>
    /// <param name="attachment">The attachment.</param>
    /// <returns>The address of a document the AI loaded from the web, the media file of a transcript, or that the user attached the file.</returns>
    private string Origin(FileAttachment attachment) => attachment switch
    {
        ManagedWebDocumentAttachment webDocument => string.Format(T("Loaded by the AI from {0}."), webDocument.SourceAddress),
        ManagedTranscriptAttachment transcript => string.Format(T("Transcribed by AI Studio from {0}."), transcript.OriginalFileName),
        _ => TA("Your attached file."),
    };

    /// <summary>
    /// Says what the AI gets of an attached image.
    /// </summary>
    /// <remarks>
    /// The chat keeps the description of an image it sent, see FileAttachment.ProvenanceId. A sent image without one was
    /// sent as it is, or not at all, and nothing stored tells which.
    /// </remarks>
    /// <param name="attachment">The attachment.</param>
    /// <returns>The notice, or null for any other file, and where nobody knows.</returns>
    private string? ImageNotice(FileAttachment attachment)
    {
        if (!attachment.IsImage)
            return null;

        return attachment.ProvenanceId is not null && this.ImageCheck?.KeptTextsReachTheAI is not false
            ? T("The AI gets a description of this image, not the image itself.")
            : this.ImageCheck?.Notice;
    }

    /// <summary>
    /// The icon of an attachment, which tells a document the AI loaded from the web and a transcript from a file of the user.
    /// </summary>
    /// <param name="attachment">The attachment.</param>
    /// <returns>The icon.</returns>
    private static string IconOf(FileAttachment attachment) => attachment switch
    {
        ManagedWebDocumentAttachment => AppIcons.WEB_DOCUMENT,
        ManagedTranscriptAttachment => AppIcons.VOICE_TRANSCRIPTION,
        _ => AppIcons.ATTACH_FILE,
    };

    /// <summary>
    /// Tells apart the versions of a file which the list holds more than once, by the time their file was saved.
    /// </summary>
    /// <param name="attachment">The attachment.</param>
    /// <param name="pathsWithSeveralVersions">The paths which the list holds more than once, see PathsWithSeveralVersions.</param>
    /// <returns>The label, or null for a file listed once, and for a version whose state AI Studio did not note.</returns>
    private string? VersionLabel(FileAttachment attachment, IReadOnlySet<string> pathsWithSeveralVersions)
    {
        if (attachment.Version is not { } version || !pathsWithSeveralVersions.Contains(attachment.FilePath))
            return null;

        return string.Format(T("Version from {0}"), CommonTools.FormatTimestampToGeneral(version.LastWriteUtc.ToLocalTime(), I18N.I.Culture));
    }

    /// <summary>
    /// Attaches what the user dropped onto this dialog and answers which files that became.
    /// </summary>
    /// <remarks>
    /// Every drop takes this way, the ones aimed at the document preview above this dialog
    /// included. That is why the list is refreshed here and nowhere else.
    /// </remarks>
    /// <param name="paths">The dropped paths, in the order the runtime delivered them.</param>
    /// <returns>The files which were attached, in the order they were dropped.</returns>
    private async Task<IReadOnlyList<FileAttachment>> AttachPathsAsync(List<string> paths)
    {
        if (this.AttachPaths is null)
            return [];

        var attached = await this.AttachPaths(paths);
        this.StateHasChanged();

        //
        // The list scrolls, so a newly attached file may well sit outside the visible part of it.
        // Saying so is cheaper than scrolling there, and the snackbar is skipped by the hit test,
        // so it never gets in the way of the next drop.
        //
        if (attached.Count > 0)
            await this.MessageBus.SendSuccess(new(AppIcons.ATTACH_FILE, attached.Count is 1
                ? string.Format(T("Attached {0}."), attached[0].FileName)
                : string.Format(T("Attached {0} files."), attached.Count)));

        return attached;
    }

    private async Task PathsDropped(List<string> paths) => await this.AttachPathsAsync(paths);

    public static async Task<HashSet<FileAttachment>> OpenDialogAsync(IDialogService dialogService, HashSet<FileAttachment> documentPaths, Func<List<string>, Task<IReadOnlyList<FileAttachment>>>? attachPaths = null, Func<bool>? isAttachingUnavailable = null, Func<FileAttachment, string, FileVersion, Task>? keepReadText = null, bool canRemove = true, AttachedImageCheck? imageCheck = null)
    {
        var dialogParameters = new DialogParameters<ReviewAttachmentsDialog>
        {
            { x => x.DocumentPaths, documentPaths },
            { x => x.CanRemove, canRemove },
            { x => x.ImageCheck, imageCheck },
        };

        if (attachPaths is not null)
            dialogParameters.Add(x => x.AttachPaths, attachPaths);

        if (isAttachingUnavailable is not null)
            dialogParameters.Add(x => x.IsAttachingUnavailable, isAttachingUnavailable);

        if (keepReadText is not null)
            dialogParameters.Add(x => x.KeepReadText, keepReadText);

        var dialogReference = await dialogService.ShowAsync<ReviewAttachmentsDialog>(TA("Your attached files"), dialogParameters, DialogOptions.FULLSCREEN);
        var dialogResult = await dialogReference.Result;
        if (dialogResult is null || dialogResult.Canceled)
            return documentPaths;

        if (dialogResult.Data is null)
            return documentPaths;

        return dialogResult.Data as HashSet<FileAttachment> ?? documentPaths;
    }

    private void DeleteAttachment(FileAttachment fileAttachment)
    {
        if (this.DocumentPaths.Remove(fileAttachment))
        {
            this.StateHasChanged();
        }
    }
    
    /// <summary>
    /// The user might want to check what we actually extract from his file and therefore give the LLM as an input.
    /// </summary>
    /// <param name="fileAttachment">The file to check.</param>
    private async Task InvestigateFile(FileAttachment fileAttachment)
    {
        var dialogParameters = new DialogParameters<DocumentCheckDialog>
        {
            { x => x.Document, fileAttachment },
            { x => x.KeepReadText, this.KeepReadText },
            { x => x.ImageCheck, this.ImageCheck },
        };

        //
        // Give the preview our own way of attaching, so a file dropped onto it lands in this list
        // as well. Not when we cannot attach anything ourselves: the preview would then claim every
        // drop and do nothing with it.
        //
        if (this.CanAttach)
        {
            dialogParameters.Add(x => x.AttachPaths, this.AttachPathsAsync);

            if (this.IsAttachingUnavailable is not null)
                dialogParameters.Add(x => x.IsAttachingUnavailable, this.IsAttachingUnavailable);
        }

        await this.DialogService.ShowAsync<DocumentCheckDialog>(T("Document Preview"), dialogParameters, DialogOptions.FULLSCREEN);
    }
}