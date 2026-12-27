using static AIStudio.Tools.TemplatePlaceholders.TemplatePlaceholderKind;

namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderCatalog
{
    private static TemplatePlaceholder[] Reports() =>
    [
        Of("report.number", TEXT, "the number of the report"),
        Of("report.period", TEXT, "the period which the report covers"),
        Of("project.name", TEXT, "the name of the project"),
        Of("project.acronym", TEXT, "the acronym of the project"),
        Of("project.number", TEXT, "the number of the project, e.g., a cost center or an element of a work breakdown"),
        Of("project.grantNumber", TEXT, "the grant number under which a funder supports the project"),
        Of("project.funder", TEXT, "the funder or funding agency of the project"),
        Of("project.lead", TEXT, "the person who leads the project"),
        Of("project.start", DATE, "the date on which the project starts"),
        Of("project.end", DATE, "the date on which the project ends"),
        Of("section.introduction", CONTENT, "the introduction"),
        Of("section.methods", CONTENT, "the methods"),
        Of("section.results", CONTENT, "the results"),
        Of("section.discussion", CONTENT, "the discussion of the results"),
        Of("section.conclusion", CONTENT, "the conclusion"),
        Of("section.outlook", CONTENT, "the outlook"),
        Of("section.acknowledgements", CONTENT, "the acknowledgements"),
        Of("section.appendix", CONTENT, "the appendix"),
        Of("review.recommendation", TEXT, "the recommendation of a review, e.g., accept or major revision"),
        Of("review.summary", CONTENT, "the summary of a review"),
        Of("review.strengths", CONTENT, "the strengths which a review names"),
        Of("review.weaknesses", CONTENT, "the weaknesses which a review names"),
        Of("review.comments", CONTENT, "the detailed comments of a review"),
        Of("milestones", CONTENT, "the milestones, as one list or table"),
        Of("milestone.name", TEXT, "the name of a milestone"),
        Of("milestone.date", DATE, "the date of a milestone"),
        Of("milestone.status", TEXT, "the status of a milestone, e.g., reached or delayed"),
        Of("risks", CONTENT, "the risks, as one list or table"),
        Of("risk.description", TEXT, "what a risk is"),
        Of("risk.probability", TEXT, "how likely a risk is"),
        Of("risk.impact", TEXT, "what a risk would cause"),
        Of("risk.mitigation", TEXT, "how a risk is reduced"),
        Of("revisions", CONTENT, "the history of the revisions of the document, as one list or table"),
        Of("revision.version", TEXT, "the version of a revision"),
        Of("revision.date", DATE, "the date of a revision"),
        Of("revision.author", TEXT, "who made a revision"),
        Of("revision.changes", TEXT, "what a revision changed"),
    ];

    private static TemplatePlaceholder[] Laboratory() =>
    [
        Of("experiment.title", TEXT, "the name of the experiment"),
        Of("experiment.number", TEXT, "the number of the experiment"),
        Of("experiment.date", DATE, "the date of the experiment"),
        Of("experiment.operator", TEXT, "the person who carries out the experiment"),
        Of("experiment.supervisor", TEXT, "the person responsible for the experiment"),
        Of("experiment.location", TEXT, "the laboratory or place of the experiment"),
        Of("experiment.witness", TEXT, "the person who witnesses the entry, e.g., in a laboratory notebook"),
        Of("experiment.hypothesis", TEXT, "the hypothesis of the experiment"),
        Of("experiment.objective", CONTENT, "the objective or research question of the experiment"),
        Of("experiment.setup", CONTENT, "the setup of the experiment"),
        Of("experiment.materials", CONTENT, "the materials and devices of the experiment"),
        Of("experiment.procedure", CONTENT, "how the experiment was carried out"),
        Of("experiment.parameters", CONTENT, "the parameters of the experiment"),
        Of("experiment.observations", CONTENT, "what was observed during the experiment"),
        Of("experiment.results", CONTENT, "the results of the experiment"),
        Of("experiment.deviations", CONTENT, "how the experiment deviated from its plan"),
        Of("experiment.safety", CONTENT, "notes on safety"),
        Of("experiment.samples", LIST, "the samples of the experiment, e.g., their IDs"),
        Of("labNotebook.number", TEXT, "the number of the laboratory notebook"),
        Of("labNotebook.page", TEXT, "the page in the laboratory notebook"),
    ];
}