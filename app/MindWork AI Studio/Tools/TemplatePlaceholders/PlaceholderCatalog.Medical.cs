using static AIStudio.Tools.TemplatePlaceholders.TemplatePlaceholderKind;

namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderCatalog
{
    private static TemplatePlaceholder[] Medical() =>
    [
        Of("patient.name", TEXT, "the name of the patient"),
        Of("patient.dateOfBirth", DATE, "the date of birth of the patient"),
        Of("patient.id", TEXT, "the number of the patient"),
        Of("patient.address", LINES, "the postal address of the patient, one line per line of the address"),
        Of("patient.insurer", TEXT, "the health insurer of the patient"),
        Of("patient.insuranceNumber", TEXT, "the insurance number of the patient"),
        Of("patient.caseNumber", TEXT, "the number of the case or stay of the patient"),
        Of("medical.department", TEXT, "the ward or department"),
        Of("medical.physician", TEXT, "the physician in charge"),
        Of("medical.referringPhysician", TEXT, "the referring physician"),
        Of("medical.admissionDate", DATE, "the date of admission"),
        Of("medical.dischargeDate", DATE, "the date of discharge"),
        Of("medical.history", CONTENT, "the medical history"),
        Of("medical.findings", CONTENT, "the findings"),
        Of("medical.diagnoses", CONTENT, "the diagnoses, e.g., with their codes"),
        Of("medical.procedures", CONTENT, "the procedures carried out"),
        Of("medical.therapy", CONTENT, "the therapy or treatment"),
        Of("medical.medication", CONTENT, "the medication"),
        Of("medical.allergies", LIST, "the allergies"),
        Of("medical.labResults", CONTENT, "the laboratory results"),
        Of("medical.recommendation", CONTENT, "the recommended further procedure"),
        Of("medical.followUp", TEXT, "when the patient is to come back"),
    ];
}