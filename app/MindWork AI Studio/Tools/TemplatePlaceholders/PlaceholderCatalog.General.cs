using static AIStudio.Tools.TemplatePlaceholders.TemplatePlaceholderKind;

namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderCatalog
{
    private static TemplatePlaceholder[] General() =>
    [
        Of("title", TEXT, "the title of the document"),
        Of("subtitle", TEXT, "the subtitle of the document"),
        Of("subject", TEXT, "the subject line of the document, e.g., of a letter"),
        Of("date", DATE, "the date of the document, e.g., of a letter or a report"),
        Of("place", TEXT, "the place where the document is written, e.g., the city before the date of a letter"),
        Of("content", CONTENT, "the main content of the document: everything which no other placeholder takes"),
        Of("summary", CONTENT, "a summary of the content, e.g., a management summary"),
        Of("abstract", CONTENT, "the abstract of a scientific text"),
        Of("keywords", LIST, "the keywords of the document"),
        Of("notes", CONTENT, "notes and remarks"),
        Of("toc", GENERATED, "the table of contents"),
        Of("chapter.title", GENERATED, "the heading of the chapter in which a page or a place lies, e.g., in a header"),
        Of("section.title", GENERATED, "the heading of the section in which a page or a place lies, one level below the chapter, e.g., in a header"),
        Of("authors", LIST, "the authors of the document"),
        Of("creator", TEXT, "the person who prepared the document and answers for it, besides further authors"),
        Of("reviewers", LIST, "the reviewers of the document, e.g., scientific reviewers or experts who assess it"),
        Of("approvers", LIST, "the people who approve the document"),
        Of("distributionList", LIST, "the further recipients of the document, e.g., the distribution list of minutes"),
        Of("attachments", LIST, "the attachments or enclosures of the document"),
        Of("references", CONTENT, "the list of references or sources"),
        Of("version", TEXT, "the version of the document"),
        Of("status", TEXT, "the status of the document, e.g., draft or final"),
        Of("classification", TEXT, "the classification or confidentiality of the document, e.g., internal or restricted"),
        Of("fileNumber", TEXT, "the file, case, or reference number under which the organization files the matter"),
        Of("ourReference", TEXT, "the reference of the sender, e.g., \"our reference\" in a letter"),
        Of("yourReference", TEXT, "the reference of the recipient, e.g., \"your reference\" in a letter"),
        Of("yourReferenceDate", DATE, "the date of the message of the recipient which the document answers"),
        Of("deadline", DATE, "a deadline which the document sets"),
    ];

    private static TemplatePlaceholder[] Correspondence() =>
    [
        Of("sender.name", TEXT, "the name of the person who sends the document"),
        Of("sender.role", TEXT, "the position or role of the sender"),
        Of("sender.organization", TEXT, "the organization of the sender"),
        Of("sender.department", TEXT, "the department of the sender"),
        Of("sender.address", LINES, "the postal address of the sender, one line per line of the address"),
        Of("sender.email", TEXT, "the email address of the sender"),
        Of("sender.phone", TEXT, "the phone number of the sender"),
        Of("recipient.name", TEXT, "the name of the recipient"),
        Of("recipient.organization", TEXT, "the organization of the recipient"),
        Of("recipient.department", TEXT, "the department of the recipient"),
        Of("recipient.address", LINES, "the postal address of the recipient as on an envelope, one line per line of the address"),
        Of("recipient.email", TEXT, "the email address of the recipient"),
        Of("letter.salutation", TEXT, "the salutation of a letter, e.g., \"Dear Ms. Example,\""),
        Of("letter.closing", TEXT, "the closing of a letter before the signature, e.g., \"Kind regards\""),
        Of("signatory.name", TEXT, "the name of the person who signs the document"),
        Of("signatory.role", TEXT, "the position or role of the person who signs the document"),
        Of("contact.details", LINES, "the contact details of the contact person, one line per detail"),
        Of("contact.name", TEXT, "the name of the contact person, e.g., of a quote"),
        Of("contact.email", TEXT, "the email address of the contact person"),
        Of("contact.phone", TEXT, "the phone number of the contact person"),
        Of("contact.department", TEXT, "the department of the contact person"),
    ];

    private static TemplatePlaceholder[] OrganizationAndPayment() =>
    [
        Of("organization.name", TEXT, "the name of the organization which issues the document"),
        Of("organization.address", LINES, "the postal address of the organization, one line per line of the address"),
        Of("organization.website", TEXT, "the website of the organization"),
        Of("organization.taxNumber", TEXT, "the national tax number of the organization, e.g., a German Steuernummer, a US EIN, an Australian ABN, a Canadian business number, or a Chinese unified social credit code"),
        Of("organization.vatId", TEXT, "the VAT or GST registration of the organization, e.g., an EU VAT ID, a UK VAT number, an Indian GSTIN, a Canadian GST/HST number, or a Japanese registration number which starts with T"),
        Of("organization.registerNumber", TEXT, "the number of the organization in a commercial or company register, e.g., of Companies House or a Japanese corporate number"),
        Of("customer.vatId", TEXT, "the VAT ID of the customer, e.g., for the reverse charge of the EU"),
        Of("payment.bankDetails", LINES, "the bank details as the content writes them, one line per detail"),
        Of("payment.accountHolder", TEXT, "the holder or beneficiary of the bank account"),
        Of("payment.bankName", TEXT, "the name of the bank"),
        Of("payment.bankBranch", TEXT, "the branch of the bank"),
        Of("payment.bankAddress", LINES, "the postal address of the bank, e.g., for international transfers"),
        Of("payment.iban", TEXT, "the IBAN of the bank account"),
        Of("payment.bic", TEXT, "the BIC of the bank, also called SWIFT code"),
        Of("payment.accountNumber", TEXT, "the number of the bank account as its country writes it, e.g., a CLABE in Mexico or a CBU in Argentina"),
        Of("payment.routingCode", TEXT, "the national code of the bank or its branch, e.g., an ABA routing number (US), a sort code (UK), an institution and transit number (CA), a BSB (AU), an IFSC (IN), a CNAPS code (CN), bank and branch codes (JP), or a Bankleitzahl (DE)"),
        Of("payment.accountType", TEXT, "the type of the bank account, e.g., checking or savings"),
        Of("payment.alias", TEXT, "an alias for instant payments, e.g., a PIX key, a UPI ID, a PayNow number, or a CBU alias"),
        Of("payment.reference", TEXT, "the payment reference which a transfer states"),
        Of("payment.terms", LINES, "the terms of payment"),
        Of("payment.dueDate", DATE, "the date by which the payment is due"),
    ];
}