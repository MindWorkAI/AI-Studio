using AIStudio.Tools.AIJobs;
using AIStudio.Tools.Media;

namespace AIStudio.Components;

/// <summary>
/// What the icon of a chat in the workspace list shows: the plain chat icon, a pulsing hourglass while
/// work on the chat is going on, a triangle while its answer waits for the user, how an answer ended
/// which the user has not seen yet, or how its transcript ended.
/// </summary>
/// <remarks>
/// Each color of the list means one thing: purple the open chat, which its row shows, blue an answer
/// which is new, orange a chat which waits for the user, red what failed, and the amber of the search
/// what it found. The amber shows only while the user searches, when a found chat shows the sign of the
/// search instead of its state. Work going on pulses in the gray of its row, in step with the steps of
/// the answer in the chat. The names of the chats stay in the color of the text, whatever their icon
/// tells.
/// </remarks>
/// <param name="Icon">The icon.</param>
/// <param name="IsPulsing">Whether work on the chat is going on, which the icon shows by pulsing, see status-pulse in app.css.</param>
/// <param name="Color">The color of the icon.</param>
/// <param name="IsStatus">Whether the icon tells a status, rather than only marking a chat.</param>
/// <remarks>
/// Every state of a transcript and of an answer has an entry in one of the tables below, so a new
/// state needs nothing but an entry of its own. <c>ChatIndicatorTests</c> fails for a state without
/// one: it would otherwise fall back to the plain icon, and the work would no longer show.
/// </remarks>
internal readonly record struct ChatIndicator(string Icon, bool IsPulsing, Color Color, bool IsStatus)
{
    /// <summary>
    /// Whether the list shows the sign of the search, see SearchFoundIcon, rather than <see cref="this.Icon"/>:
    /// the magnifier in the search's own color, which no color of MudBlazor names.
    /// </summary>
    public bool ShowsSearchSign { get; init; }

    public static readonly ChatIndicator PLAIN = new(AppIcons.CHAT_IN_LIST, IsPulsing: false, Color.Inherit, IsStatus: false);

    /// <summary>
    /// A chat whose messages, attached files, or sources hold words of the search: the plain sign of the
    /// search, whatever the state of the chat, also for the open chat and for one whose name holds the
    /// words as well. While the user searches, what counts is whether a chat holds the words. Its state
    /// shows again once the search ends. A chat found by its name only keeps its own icon, and its name
    /// shows the marked words.
    /// </summary>
    public static readonly ChatIndicator FOUND_IN_CHAT = new(AppIcons.FOUND_BY_SEARCH, IsPulsing: false, Color.Inherit, IsStatus: true) { ShowsSearchSign = true };

    /// <summary>
    /// An answer being written or a transcript being made: the hourglass, pulsing in the gray of its row.
    /// Without motion, the hourglass alone still tells that work goes on.
    /// </summary>
    private static readonly ChatIndicator WORK_GOING_ON = new(AppIcons.PENDING, IsPulsing: true, Color.Inherit, IsStatus: true);

    /// <summary>
    /// An answer which waits for the user to confirm a tool call: the triangle of the confirmation, in orange,
    /// as on the tile of an assistant, on the card of the confirmation, and in its notification.
    /// </summary>
    /// <remarks>
    /// It does not pulse, since nothing goes on until the user decides. Its shape is no bubble, so that it
    /// tells a chat which needs the user from a failed answer also without its color.
    /// </remarks>
    public static readonly ChatIndicator WAITING_FOR_CONFIRMATION = new(AppIcons.TOOL_CALL_AWAITS_CONFIRMATION, IsPulsing: false, Color.Warning, IsStatus: true);

    /// <summary>
    /// An answer which was written while the chat was not open, and which the user has not read yet, or
    /// a transcript which was made meanwhile, also one with warnings.
    /// </summary>
    /// <remarks>
    /// In the blue of the info color, which marks nothing else in the list, see the remarks of this type.
    /// </remarks>
    public static readonly ChatIndicator ANSWER_UNREAD = new(AppIcons.CHAT_WITH_UNREAD_ANSWER, IsPulsing: false, Color.Info, IsStatus: true);

    /// <summary>
    /// An answer or a transcript which failed while the chat was not open, before the user saw it.
    /// </summary>
    public static readonly ChatIndicator ANSWER_FAILED = new(AppIcons.CHAT_WITH_FAILED_ANSWER, IsPulsing: false, Color.Error, IsStatus: true);

    /// <summary>
    /// What each state of a transcript shows: what an answer shows, see UNSEEN_ANSWER_STATES.
    /// </summary>
    /// <remarks>
    /// A transcript pulses in all of its steps, so that one run shows one icon instead
    /// of flickering. How it ended shows until the user opens the chat: a new answer's bubble, also
    /// with warnings, which the chat then shows, or a failed answer's. A transcript the user canceled
    /// needs no mark. The service keeps how a transcript ended only until the chat shows it, see
    /// MediaTranscriptionService.TryConsumeOutcome, so the mark leaves the list as the chat opens.
    /// </remarks>
    internal static readonly IReadOnlyDictionary<MediaImportStatus, ChatIndicator> TRANSCRIPT_STATES = new Dictionary<MediaImportStatus, ChatIndicator>
    {
        [MediaImportStatus.QUEUED] = WORK_GOING_ON,
        [MediaImportStatus.RUNNING] = WORK_GOING_ON,
        [MediaImportStatus.CANCELING] = WORK_GOING_ON,
        [MediaImportStatus.SUCCEEDED] = ANSWER_UNREAD,
        [MediaImportStatus.WARNING] = ANSWER_UNREAD,
        [MediaImportStatus.FAILED] = ANSWER_FAILED,
        [MediaImportStatus.CANCELLED] = PLAIN,
    };

    /// <summary>
    /// What each state of an answer shows once the user has seen how it ended, or while it runs.
    /// </summary>
    /// <remarks>
    /// An answer pulses in all of its steps: while it waits in the queue, while it waits
    /// for the model's first words, and while it is being written. While it waits for the user to
    /// confirm a tool call, it shows <see cref="WAITING_FOR_CONFIRMATION"/> instead. Afterwards, the
    /// chat shows its plain icon again, since the answer itself tells how it ended.
    /// </remarks>
    internal static readonly IReadOnlyDictionary<AIJobStatus, ChatIndicator> ANSWER_STATES = new Dictionary<AIJobStatus, ChatIndicator>
    {
        [AIJobStatus.NONE] = PLAIN,
        [AIJobStatus.QUEUED] = WORK_GOING_ON,
        [AIJobStatus.WAITING_FOR_REMOTE] = WORK_GOING_ON,
        [AIJobStatus.RUNNING] = WORK_GOING_ON,
        [AIJobStatus.WAITING_FOR_APPROVAL] = WAITING_FOR_CONFIRMATION,
        [AIJobStatus.COMPLETED] = PLAIN,
        [AIJobStatus.CANCELED] = PLAIN,
        [AIJobStatus.FAILED] = PLAIN,
    };

    /// <summary>
    /// What each state of an answer shows while the user has not seen how it ended.
    /// </summary>
    /// <remarks>
    /// An answer written or failed while its chat was not open stays marked until the chat opens,
    /// see <see cref="AIJobSnapshot.IsOutcomeSeen"/>; one which stopped early counts as failed, see
    /// ContentText.End. An answer the user canceled needs no mark,
    /// one which still runs pulses, and one which waits for the user shows the triangle, as with
    /// <see cref="ANSWER_STATES"/>.
    /// </remarks>
    internal static readonly IReadOnlyDictionary<AIJobStatus, ChatIndicator> UNSEEN_ANSWER_STATES = new Dictionary<AIJobStatus, ChatIndicator>
    {
        [AIJobStatus.NONE] = PLAIN,
        [AIJobStatus.QUEUED] = WORK_GOING_ON,
        [AIJobStatus.WAITING_FOR_REMOTE] = WORK_GOING_ON,
        [AIJobStatus.RUNNING] = WORK_GOING_ON,
        [AIJobStatus.WAITING_FOR_APPROVAL] = WAITING_FOR_CONFIRMATION,
        [AIJobStatus.COMPLETED] = ANSWER_UNREAD,
        [AIJobStatus.CANCELED] = PLAIN,
        [AIJobStatus.FAILED] = ANSWER_FAILED,
    };

    /// <summary>
    /// What the icon of a chat shows, given the state of its transcript and of its answer.
    /// </summary>
    /// <remarks>
    /// Work going on comes first, then how an answer ended which the user has not seen yet, then
    /// how the last transcript ended. Otherwise, an answer being written after a finished transcript
    /// would hide behind the icon of that transcript, and so would the news of an answer.
    /// </remarks>
    /// <param name="transcriptState">The state of the chat's transcript, or null when there is none.</param>
    /// <param name="answerState">The state of the chat's answer, or null when there is none.</param>
    /// <param name="isAnswerOutcomeSeen">Whether the user has seen how the answer ended, see <see cref="AIJobSnapshot.IsOutcomeSeen"/>.</param>
    public static ChatIndicator Of(MediaImportStatus? transcriptState, AIJobStatus? answerState, bool isAnswerOutcomeSeen = true)
    {
        var transcript = transcriptState is { } transcriptValue ? TRANSCRIPT_STATES.GetValueOrDefault(transcriptValue, PLAIN) : PLAIN;
        if (transcript.IsPulsing)
            return transcript;

        var answerStates = isAnswerOutcomeSeen ? ANSWER_STATES : UNSEEN_ANSWER_STATES;
        var answer = answerState is { } answerValue ? answerStates.GetValueOrDefault(answerValue, PLAIN) : PLAIN;
        return answer.IsPulsing || answer.IsStatus ? answer : transcript;
    }
}