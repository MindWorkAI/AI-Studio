using static AIStudio.Tools.TemplatePlaceholders.TemplatePlaceholderKind;

namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderCatalog
{
    private static TemplatePlaceholder[] Legal() =>
    [
        Of("court.name", TEXT, "the name of the court"),
        Of("court.division", TEXT, "the chamber, division, or senate of the court"),
        Of("case.number", TEXT, "the docket or file number of the case at the court"),
        Of("case.title", TEXT, "the title of the case, e.g., \"Example v. Sample\""),
        Of("case.subject", TEXT, "what the case is about"),
        Of("case.value", TEXT, "the amount in dispute"),
        Of("case.claimant", TEXT, "the claimant or plaintiff"),
        Of("case.defendant", TEXT, "the defendant"),
        Of("case.claimantCounsel", TEXT, "the counsel of the claimant"),
        Of("case.defendantCounsel", TEXT, "the counsel of the defendant"),
        Of("case.judges", LIST, "the judges"),
        Of("case.witnesses", LIST, "the witnesses"),
        Of("case.experts", LIST, "the experts"),
        Of("case.hearingDate", DATE, "the date of the hearing"),
        Of("case.facts", CONTENT, "the facts of the case"),
        Of("case.motions", CONTENT, "the motions or claims of the parties"),
        Of("case.evidence", CONTENT, "the evidence"),
        Of("case.reasoning", CONTENT, "the reasoning of a decision or a brief"),
        Of("case.ruling", CONTENT, "the operative part of a decision"),
        Of("client.name", TEXT, "the name of the client"),
        Of("client.number", TEXT, "the number of the client"),
        Of("attorney.name", TEXT, "the name of the attorney"),
        Of("attorney.firm", TEXT, "the law firm of the attorney"),
        Of("contract.number", TEXT, "the number of the contract"),
        Of("contract.title", TEXT, "the title of the contract"),
        Of("contract.parties", LINES, "the parties of the contract, one per line"),
        Of("contract.subject", CONTENT, "the subject matter of the contract"),
        Of("contract.start", DATE, "the date on which the contract starts"),
        Of("contract.end", DATE, "the date on which the contract ends"),
        Of("contract.noticePeriod", TEXT, "the period of notice"),
        Of("contract.remuneration", TEXT, "the remuneration or price"),
        Of("contract.clauses", CONTENT, "the clauses of the contract"),
        Of("contract.signingPlace", TEXT, "the place where the contract is signed"),
        Of("contract.signingDate", DATE, "the date on which the contract is signed"),
    ];
}