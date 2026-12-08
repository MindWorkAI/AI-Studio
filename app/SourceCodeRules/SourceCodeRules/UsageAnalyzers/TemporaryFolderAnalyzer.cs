using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SourceCodeRules.UsageAnalyzers;

/// <summary>
/// Refuses the temporary folder of the system: Path.GetTempPath and Path.GetTempFileName.
/// </summary>
/// <remarks>
/// On many Linux systems, the temporary folder of the system lives in memory (tmpfs). In a Flatpak, it always does,
/// limited to a tenth of the memory, and a recording or a document with videos takes hundreds of megabytes there.
/// Besides, all users of a Linux computer share /tmp. AI Studio therefore keeps its temporary files in a folder of its
/// own below the data directory, which it empties when it starts and when it stops: TemporaryFiles of the app. Code
/// which needs the folder of the system all the same, such as a diagnostic which has to outlast a restart, says why
/// with a pragma.
/// </remarks>
#pragma warning disable RS1038
[DiagnosticAnalyzer(LanguageNames.CSharp)]
#pragma warning restore RS1038
public sealed class TemporaryFolderAnalyzer : DiagnosticAnalyzer
{
    private const string DIAGNOSTIC_ID = Identifier.TEMPORARY_FOLDER_ANALYZER;

    private const string TITLE = "Temporary files go into the temporary folder of AI Studio";

    private const string MESSAGE_FORMAT = "'Path.{0}' uses the temporary folder of the system, which lives in memory on many Linux systems; use TemporaryFiles instead";

    private const string DESCRIPTION = "The temporary folder of the system lives in memory on many Linux systems and always in a Flatpak, and all users of a Linux computer share it. Use TemporaryFiles, which keeps temporary files below the data directory of AI Studio.";

    private const string CATEGORY = "Usage";

    private static readonly DiagnosticDescriptor RULE = new(DIAGNOSTIC_ID, TITLE, MESSAGE_FORMAT, CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true, description: DESCRIPTION);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [RULE];

    public override void Initialize(AnalysisContext context)
    {
        // The code block of a .razor file ends up in generated code, and the Razor compiler maps the diagnostic back:
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        context.RegisterOperationAction(AnalyzeMethodReference, OperationKind.MethodReference);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        Report(context, invocation.TargetMethod, invocation.Syntax);
    }

    private static void AnalyzeMethodReference(OperationAnalysisContext context)
    {
        var reference = (IMethodReferenceOperation)context.Operation;
        Report(context, reference.Method, reference.Syntax);
    }

    private static void Report(OperationAnalysisContext context, IMethodSymbol method, SyntaxNode syntax)
    {
        if (method.Name is not ("GetTempPath" or "GetTempFileName") || method.ContainingType.ToDisplayString() is not "System.IO.Path")
            return;

        context.ReportDiagnostic(Diagnostic.Create(RULE, syntax.GetLocation(), method.Name));
    }
}