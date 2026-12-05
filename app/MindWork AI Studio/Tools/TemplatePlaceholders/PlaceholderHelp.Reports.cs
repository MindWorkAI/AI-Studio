namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderHelp
{
    private static PlaceholderHelpRow[] Reports() =>
    [
        Row(TB("Number and period of a report"), "report.number", "report.period"),
        Row(TB("Name, acronym, and number of the project"), "project.name", "project.acronym", "project.number"),
        Row(TB("Grant number, funder, and lead of the project"), "project.grantNumber", "project.funder", "project.lead"),
        Row(TB("Start and end of the project"), "project.start", "project.end"),
        Row(TB("Chapters whose headings the template gives: introduction, methods, results, and discussion"), "section.introduction", "section.methods", "section.results", "section.discussion"),
        Row(TB("Further chapters whose headings the template gives: conclusion, outlook, acknowledgements, and appendix"), "section.conclusion", "section.outlook", "section.acknowledgements", "section.appendix"),
        Row(TB("Recommendation of a review, e.g., accept"), "review.recommendation"),
        Row(TB("Summary, strengths, weaknesses, and comments of a review"), "review.summary", "review.strengths", "review.weaknesses", "review.comments"),
        Row(TB("Milestones, risks, and the history of revisions, each as one block"), "milestones", "risks", "revisions"),
        Row(TB("Name and status of a milestone"), "milestone.name", "milestone.status"),
        Row(TB("Date of a milestone"), "milestone.date"),
        Row(TB("Description, probability, impact, and mitigation of a risk"), "risk.description", "risk.probability", "risk.impact", "risk.mitigation"),
        Row(TB("Version, author, and changes of a revision"), "revision.version", "revision.author", "revision.changes"),
        Row(TB("Date of a revision"), "revision.date"),
    ];

    private static PlaceholderHelpRow[] Laboratory() =>
    [
        Row(TB("Name, number, and laboratory of the experiment"), "experiment.title", "experiment.number", "experiment.location"),
        Row(TB("Date of the experiment"), "experiment.date"),
        Row(TB("Person who carries out the experiment, person responsible, and witness"), "experiment.operator", "experiment.supervisor", "experiment.witness"),
        Row(TB("Hypothesis of the experiment"), "experiment.hypothesis"),
        Row(TB("Objective, setup, and materials and devices of the experiment"), "experiment.objective", "experiment.setup", "experiment.materials"),
        Row(TB("Procedure, parameters, and observations of the experiment"), "experiment.procedure", "experiment.parameters", "experiment.observations"),
        Row(TB("Results, deviations from the plan, and notes on safety"), "experiment.results", "experiment.deviations", "experiment.safety"),
        Row(TB("Samples of the experiment"), "experiment.samples"),
        Row(TB("Laboratory notebook and page"), "labNotebook.number", "labNotebook.page"),
    ];
}