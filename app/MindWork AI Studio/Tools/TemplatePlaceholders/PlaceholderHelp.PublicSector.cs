namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderHelp
{
    private static PlaceholderHelpRow[] PublicSector() =>
    [
        Row(TB("Releasability marking, copy number, and issuing office of a classified document"), "security.releasability", "security.copyNumber", "security.originator"),
        Row(TB("Authority with its department and the officer in charge"), "authority.name", "authority.department", "authority.officer"),
        Row(TB("Number of an application"), "application.number"),
        Row(TB("Date of an application"), "application.date"),
        Row(TB("Name of the applicant"), "applicant.name"),
        Row(TB("Postal address of the applicant"), "applicant.address"),
        Row(TB("Legal basis and fee of an administrative decision"), "notice.legalBasis", "notice.fee"),
        Row(TB("Ruling and reasoning of an administrative decision"), "notice.ruling", "notice.reasoning"),
    ];

    private static PlaceholderHelpRow[] Trips() =>
    [
        Row(TB("Destination and purpose of a business trip"), "trip.destination", "trip.purpose"),
        Row(TB("Start and end of a business trip"), "trip.start", "trip.end"),
        Row(TB("People who travel"), "trip.travelers"),
        Row(TB("Costs of a business trip"), "trip.costs"),
    ];

    private static PlaceholderHelpRow[] Education() =>
    [
        Row(TB("University, faculty, and chair or institute"), "university.name", "university.faculty", "university.institute"),
        Row(TB("Name, student ID, degree program, degree, and semester of a student"), "student.name", "student.id", "student.program", "student.degree", "student.semester"),
        Row(TB("Title, number, term, lecturer, and credits of a course"), "course.title", "course.number", "course.term", "course.lecturer", "course.credits"),
        Row(TB("Title, kind, and supervisor of a thesis"), "thesis.title", "thesis.type", "thesis.supervisor"),
        Row(TB("Examiners of a thesis"), "thesis.examiners"),
        Row(TB("Submission and defense of a thesis"), "thesis.submissionDate", "thesis.defenseDate"),
        Row(TB("Grade and examiner of an exam"), "exam.grade", "exam.examiner"),
        Row(TB("Date of an exam"), "exam.date"),
    ];
}