using AIStudio.Tools.DocumentTemplateFilling;

namespace AIStudio.Tools.ToolCallingSystem.ToolCallingImplementations.FileWriting;

/// <summary>
/// Tells the user who waits for a tool what the AI task which fills a document template does, in the words of an export.
/// </summary>
/// <remarks>
/// Progress&lt;T&gt; would hand each step to the thread pool, where a later one may overtake an earlier one, cf. DocumentExportStepProgress.
/// </remarks>
/// <param name="report">Shows the progress of the call, see ToolExecutionContext.ReportProgress.</param>
internal sealed class DocumentTemplateStepProgress(Action<ToolProgress> report) : IProgress<DocumentTemplateFillingStep>
{
    public void Report(DocumentTemplateFillingStep value) => report(new ToolProgress(DocumentExport.StepTextOf(value)));
}