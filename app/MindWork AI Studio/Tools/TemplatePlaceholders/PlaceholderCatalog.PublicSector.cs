using static AIStudio.Tools.TemplatePlaceholders.TemplatePlaceholderKind;

namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderCatalog
{
    private static TemplatePlaceholder[] PublicSector() =>
    [
        Of("security.releasability", TEXT, "to whom the document may be released, e.g., a releasability marking"),
        Of("security.copyNumber", TEXT, "the number of this copy of the document"),
        Of("security.originator", TEXT, "the office which issues the document"),
        Of("authority.name", TEXT, "the name of the authority"),
        Of("authority.department", TEXT, "the department or unit of the authority"),
        Of("authority.officer", TEXT, "the officer in charge of the matter"),
        Of("application.number", TEXT, "the number of the application"),
        Of("application.date", DATE, "the date of the application"),
        Of("applicant.name", TEXT, "the name of the applicant"),
        Of("applicant.address", LINES, "the postal address of the applicant, one line per line of the address"),
        Of("notice.ruling", CONTENT, "what an administrative decision decides"),
        Of("notice.reasoning", CONTENT, "the reasoning of an administrative decision"),
        Of("notice.legalBasis", TEXT, "the legal basis of an administrative decision"),
        Of("notice.fee", TEXT, "the fee of an administrative decision"),
        Of("trip.destination", TEXT, "the destination of a business trip"),
        Of("trip.purpose", TEXT, "the purpose of a business trip"),
        Of("trip.start", DATE, "the date on which a business trip starts"),
        Of("trip.end", DATE, "the date on which a business trip ends"),
        Of("trip.travelers", LIST, "the people who travel"),
        Of("trip.costs", CONTENT, "the costs of a business trip"),
    ];

    private static TemplatePlaceholder[] Education() =>
    [
        Of("university.name", TEXT, "the name of the university"),
        Of("university.faculty", TEXT, "the faculty or school"),
        Of("university.institute", TEXT, "the chair or institute"),
        Of("student.name", TEXT, "the name of the student"),
        Of("student.id", TEXT, "the student ID or matriculation number"),
        Of("student.program", TEXT, "the degree program of the student"),
        Of("student.degree", TEXT, "the degree the student aims at"),
        Of("student.semester", TEXT, "the semester of the student"),
        Of("course.title", TEXT, "the title of the course"),
        Of("course.number", TEXT, "the number of the course"),
        Of("course.term", TEXT, "the term of the course, e.g., winter term 2026/27"),
        Of("course.lecturer", TEXT, "the lecturer of the course"),
        Of("course.credits", TEXT, "the credits of the course"),
        Of("thesis.title", TEXT, "the title of the thesis"),
        Of("thesis.type", TEXT, "the kind of thesis, e.g., bachelor's thesis or dissertation"),
        Of("thesis.supervisor", TEXT, "the supervisor of the thesis"),
        Of("thesis.examiners", LIST, "the examiners of the thesis"),
        Of("thesis.submissionDate", DATE, "the date on which the thesis is submitted"),
        Of("thesis.defenseDate", DATE, "the date of the defense of the thesis"),
        Of("exam.date", DATE, "the date of the exam"),
        Of("exam.grade", TEXT, "the grade of the exam"),
        Of("exam.examiner", TEXT, "the examiner"),
    ];
}