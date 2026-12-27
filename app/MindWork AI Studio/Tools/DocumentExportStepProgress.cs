using AIStudio.Tools.DocumentTemplateFilling;

namespace AIStudio.Tools;

/// <summary>
/// Passes the steps of the AI task which fills a document template on to the notification of the export, right away
/// and in their order.
/// </summary>
/// <remarks>
/// Progress&lt;T&gt; would hand each step to the thread pool, as the export runs without a synchronization context,
/// where a later step may overtake an earlier one and the notification would end on a step which is over.
/// </remarks>
/// <param name="progress">The progress of the export, which its notification shows.</param>
internal sealed class DocumentExportStepProgress(FileExportProgress progress) : IProgress<DocumentTemplateFillingStep>
{
    public void Report(DocumentTemplateFillingStep value) => progress.Report(DocumentExport.StepTextOf(value));
}