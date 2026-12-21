namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderHelp
{
    private static PlaceholderHelpRow[] Meetings() =>
    [
        Row(TB("Topic, kind, and number of the meeting"), "meeting.title", "meeting.type", "meeting.number"),
        Row(TB("Date of the meeting or event"), "meeting.date"),
        Row(TB("Start and end of the meeting"), "meeting.start", "meeting.end"),
        Row(TB("Place, room, or link of the meeting"), "meeting.location"),
        Row(TB("Chair and minute taker"), "meeting.chair", "meeting.minuteTaker"),
        Row(TB("Participants, absentees, and guests"), "meeting.participants", "meeting.absentees", "meeting.guests"),
        Row(TB("Agenda"), "meeting.agenda"),
        Row(TB("Date of the invitation and of the next meeting"), "meeting.invitationDate", "meeting.nextDate"),
        Row(TB("Number of the minutes"), "minutes.number"),
        Row(TB("What was reported and discussed in the meeting"), "minutes.content"),
        Row(TB("Decisions of the meeting"), "minutes.decisions"),
        Row(TB("Tasks as one list"), "actionItems"),
        Row(TB("Number, title, and presenter of an agenda item"), "agendaItem.number", "agendaItem.title", "agendaItem.presenter"),
        Row(TB("What was reported and discussed about an agenda item"), "agendaItem.content"),
        Row(TB("Decisions, tasks, and notes of an agenda item, often empty"), "agendaItem.decisions", "agendaItem.actions"),
        Row(TB("Who is responsible for the tasks of an agenda item"), "agendaItem.responsible"),
        Row(TB("When the tasks of an agenda item are due"), "agendaItem.dueDate"),
        Row(TB("Number, description, responsible person, and status of a task"), "actionItem.number", "actionItem.task", "actionItem.responsible", "actionItem.status"),
        Row(TB("When a task is due"), "actionItem.dueDate"),
        Row(TB("Name, organization, role, and attendance of a participant"), "participant.name", "participant.organization", "participant.role", "participant.attendance"),
    ];
}