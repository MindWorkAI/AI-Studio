namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderHelp
{
    private static PlaceholderHelpRow[] General() =>
    [
        Row(TB("Title and subtitle of the document"), "title", "subtitle"),
        Row(TB("Subject line, e.g., of a letter"), "subject"),
        Row(TB("Date of the document"), "date"),
        Row(TB("Place where the document is written, e.g., before the date of a letter"), "place"),
        Row(TB("Main content: everything which no other placeholder takes. Without the AI, the whole content goes here."), "content"),
        Row(TB("Summary and abstract"), "summary", "abstract"),
        Row(TB("Keywords"), "keywords"),
        Row(TB("Notes and remarks"), "notes"),
        Row(TB("Table of contents, which AI Studio inserts as a field of Word"), "toc"),
        Row(TB("Headings of the current chapter and section, e.g., in a header: Word shows them on every page"), "chapter.title", "section.title"),
        Row(TB("Authors, reviewers, and the people who approve the document"), "authors", "reviewers", "approvers"),
        Row(TB("Person who prepared the document and answers for it, besides the other authors"), "creator"),
        Row(TB("Further recipients and attachments"), "distributionList", "attachments"),
        Row(TB("List of references or sources"), "references"),
        Row(TB("Version and status, e.g., draft"), "version", "status"),
        Row(TB("Classification or confidentiality, e.g., internal"), "classification"),
        Row(TB("File or case number under which the organization files the matter"), "fileNumber"),
        Row(TB("References of the sender and of the recipient, e.g., in a letter"), "ourReference", "yourReference"),
        Row(TB("Date of the message of the recipient which the document answers"), "yourReferenceDate"),
        Row(TB("Deadline which the document sets"), "deadline"),
    ];

    private static PlaceholderHelpRow[] Correspondence() =>
    [
        Row(TB("Sender with role, organization, and department"), "sender.name", "sender.role", "sender.organization", "sender.department"),
        Row(TB("Postal address of the sender"), "sender.address"),
        Row(TB("Email address and phone number of the sender"), "sender.email", "sender.phone"),
        Row(TB("Recipient with organization and department"), "recipient.name", "recipient.organization", "recipient.department"),
        Row(TB("Postal address of the recipient, as on an envelope"), "recipient.address"),
        Row(TB("Email address of the recipient"), "recipient.email"),
        Row(TB("Salutation and closing of a letter"), "letter.salutation", "letter.closing"),
        Row(TB("Person who signs the document, with role"), "signatory.name", "signatory.role"),
        Row(TB("Contact details as one block"), "contact.details"),
        Row(TB("Contact person with email address, phone number, and department"), "contact.name", "contact.email", "contact.phone", "contact.department"),
    ];

    private static PlaceholderHelpRow[] OrganizationAndPayment() =>
    [
        Row(TB("Name and website of the organization which issues the document"), "organization.name", "organization.website"),
        Row(TB("Postal address of the organization"), "organization.address"),
        Row(TB("National tax number, e.g., Steuernummer (DE), EIN (US), ABN (AU), business number (CA), or unified social credit code (CN)"), "organization.taxNumber"),
        Row(TB("VAT or GST registration, e.g., VAT ID (EU), VAT number (UK), GSTIN (IN), GST/HST number (CA), or registration number starting with T (JP)"), "organization.vatId"),
        Row(TB("Number in a commercial or company register, e.g., of Companies House or a corporate number (JP)"), "organization.registerNumber"),
        Row(TB("VAT ID of the customer, e.g., for the reverse charge in the EU"), "customer.vatId"),
        Row(TB("Bank details as one block, as the content writes them: the most robust choice in every country"), "payment.bankDetails"),
        Row(TB("Holder or beneficiary of the bank account"), "payment.accountHolder"),
        Row(TB("Bank and branch"), "payment.bankName", "payment.bankBranch"),
        Row(TB("Postal address of the bank, e.g., for international transfers"), "payment.bankAddress"),
        Row(TB("IBAN and BIC, which is also called SWIFT code"), "payment.iban", "payment.bic"),
        Row(TB("Account number as its country writes it, e.g., CLABE (MX), CBU or CVU (AR), or CCI (PE)"), "payment.accountNumber"),
        Row(TB("National code of the bank, e.g., ABA routing number (US), sort code (UK), institution and transit number (CA), BSB (AU), IFSC (IN), CNAPS code (CN), bank and branch code (JP), or Bankleitzahl (DE)"), "payment.routingCode"),
        Row(TB("Type of the bank account, e.g., checking or savings"), "payment.accountType"),
        Row(TB("Alias for instant payments, e.g., PIX key (BR), UPI ID (IN), PayNow (SG), or alias CBU (AR)"), "payment.alias"),
        Row(TB("Payment reference"), "payment.reference"),
        Row(TB("Terms of payment"), "payment.terms"),
        Row(TB("Date by which the payment is due"), "payment.dueDate"),
    ];
}