namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderHelp
{
    private static PlaceholderHelpRow[] Medical() =>
    [
        Row(TB("Patient with number, health insurer, insurance number, and case number"), "patient.name", "patient.id", "patient.insurer", "patient.insuranceNumber", "patient.caseNumber"),
        Row(TB("Date of birth of the patient"), "patient.dateOfBirth"),
        Row(TB("Postal address of the patient"), "patient.address"),
        Row(TB("Ward, physician in charge, referring physician, and when the patient comes back"), "medical.department", "medical.physician", "medical.referringPhysician", "medical.followUp"),
        Row(TB("Admission and discharge"), "medical.admissionDate", "medical.dischargeDate"),
        Row(TB("Medical history, findings, diagnoses, and procedures"), "medical.history", "medical.findings", "medical.diagnoses", "medical.procedures"),
        Row(TB("Therapy, medication, laboratory results, and recommended further procedure"), "medical.therapy", "medical.medication", "medical.labResults", "medical.recommendation"),
        Row(TB("Allergies"), "medical.allergies"),
    ];
}