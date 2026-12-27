using static AIStudio.Tools.TemplatePlaceholders.TemplatePlaceholderKind;

namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderCatalog
{
    private static TemplatePlaceholder[] Meetings() =>
    [
        Of("meeting.title", TEXT, "the title or topic of the meeting, session, or event"),
        Of("meeting.type", TEXT, "the kind of meeting, e.g., a weekly meeting or a kickoff"),
        Of("meeting.number", TEXT, "the number of the meeting in a series of meetings"),
        Of("meeting.date", DATE, "the date of the meeting, session, or event"),
        Of("meeting.start", TIME, "the time at which the meeting starts"),
        Of("meeting.end", TIME, "the time at which the meeting ends"),
        Of("meeting.location", TEXT, "where the meeting takes place, e.g., a room or a link"),
        Of("meeting.chair", TEXT, "the person who chairs the meeting"),
        Of("meeting.minuteTaker", TEXT, "the person who takes the minutes"),
        Of("meeting.participants", LIST, "the people who take part in the meeting"),
        Of("meeting.absentees", LIST, "the people who are excused or absent"),
        Of("meeting.guests", LIST, "the guests of the meeting"),
        Of("meeting.agenda", CONTENT, "the agenda of the meeting"),
        Of("meeting.invitationDate", DATE, "the date of the invitation to the meeting"),
        Of("meeting.nextDate", DATE, "the date of the next meeting"),
        Of("minutes.number", TEXT, "the number of the minutes"),
        Of("minutes.content", CONTENT, "what was reported, discussed, and said in the meeting"),
        Of("minutes.decisions", CONTENT, "the decisions which the meeting took"),
        Of("actionItems", CONTENT, "the tasks which follow from the meeting, as one list"),
        Of("agendaItem.number", TEXT, "the number of an agenda item"),
        Of("agendaItem.title", TEXT, "the title of an agenda item"),
        Of("agendaItem.presenter", TEXT, "who presents an agenda item"),
        Of("agendaItem.content", CONTENT, "what was reported, discussed, and said about an agenda item"),
        Of("agendaItem.decisions", LINES, "the decisions taken on an agenda item; empty when there are none"),
        Of("agendaItem.actions", LINES, "the tasks or notes which follow from an agenda item, e.g., \"Ms. Example sends the invitation\"; empty when there are none"),
        Of("agendaItem.responsible", TEXT, "who is responsible for the tasks of an agenda item"),
        Of("agendaItem.dueDate", DATE, "when the tasks of an agenda item are due"),
        Of("actionItem.number", TEXT, "the number of a task"),
        Of("actionItem.task", TEXT, "what has to be done"),
        Of("actionItem.responsible", TEXT, "who is responsible for a task"),
        Of("actionItem.dueDate", DATE, "when a task is due"),
        Of("actionItem.status", TEXT, "the status of a task, e.g., open or done"),
        Of("participant.name", TEXT, "the name of a participant"),
        Of("participant.organization", TEXT, "the organization of a participant"),
        Of("participant.role", TEXT, "the role of a participant in the meeting"),
        Of("participant.attendance", TEXT, "whether a participant attended, e.g., present or excused"),
    ];
}