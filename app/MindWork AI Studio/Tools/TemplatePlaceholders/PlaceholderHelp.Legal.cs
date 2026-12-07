namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderHelp
{
    private static PlaceholderHelpRow[] Legal() =>
    [
        Row(TB("Court with its chamber or division"), "court.name", "court.division"),
        Row(TB("Docket number, title, subject, and amount in dispute of a case"), "case.number", "case.title", "case.subject", "case.value"),
        Row(TB("Parties of a case and their counsel"), "case.claimant", "case.defendant", "case.claimantCounsel", "case.defendantCounsel"),
        Row(TB("Judges, witnesses, and experts"), "case.judges", "case.witnesses", "case.experts"),
        Row(TB("Date of the hearing"), "case.hearingDate"),
        Row(TB("Facts, motions, and evidence of a case"), "case.facts", "case.motions", "case.evidence"),
        Row(TB("Reasoning and operative part of a decision"), "case.reasoning", "case.ruling"),
        Row(TB("Client with number, attorney, and law firm"), "client.name", "client.number", "attorney.name", "attorney.firm"),
        Row(TB("Number, title, period of notice, remuneration, and place of signing of a contract"), "contract.number", "contract.title", "contract.noticePeriod", "contract.remuneration", "contract.signingPlace"),
        Row(TB("Parties of a contract, one per line"), "contract.parties"),
        Row(TB("Start, end, and date of signing of a contract"), "contract.start", "contract.end", "contract.signingDate"),
        Row(TB("Subject matter and clauses of a contract"), "contract.subject", "contract.clauses"),
    ];
}