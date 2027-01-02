using System.Text.Json.Serialization;

using AIStudio.AIOperations.DataSourceChoice;
using AIStudio.AIOperations.DocumentStructureAnalysis;
using AIStudio.AIOperations.DocumentTemplateFilling;
using AIStudio.AIOperations.ImageDescription;
using AIStudio.AIOperations.ImageQuestion;
using AIStudio.AIOperations.MailTrust;
using AIStudio.AIOperations.PluginAudit;
using AIStudio.AIOperations.RetrievalContextValidation;

namespace AIStudio.AIOperations;

/// <summary>
/// The contracts with which System.Text.Json reads the answers of models to AI operations, built at compile time.
/// </summary>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(List<SelectedDataSource>))]
[JsonSerializable(typeof(RetrievalContextValidationAnswer))]
[JsonSerializable(typeof(PluginAuditResult))]
[JsonSerializable(typeof(DocumentStructureAnswer))]
[JsonSerializable(typeof(DocumentTemplateFillingAnswer))]
[JsonSerializable(typeof(ImageDescriptionAnswer))]
[JsonSerializable(typeof(ImageQuestionAnswer))]
[JsonSerializable(typeof(MailTrustAnswer))]
internal sealed partial class AIOperationsJsonContext : JsonSerializerContext;