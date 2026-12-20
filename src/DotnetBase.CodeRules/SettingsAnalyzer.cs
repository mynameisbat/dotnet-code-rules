using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotnetBase.CodeRules;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SettingsAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.RuleSeverity);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationAction(AnalyzeCompilation);
    }

    private static void AnalyzeCompilation(CompilationAnalysisContext context)
    {
        bool isTestProject = IsTestProject(context.Options.AnalyzerConfigOptionsProvider);
        SyntaxTree[] trees = [.. context.Compilation.SyntaxTrees.Where(tree => !SourcePath.IsGenerated(tree.FilePath))];
        foreach (string id in RuleCatalog.CodeRuleIds.Concat(RuleCatalog.ProtectedIds))
        {
            if (isTestProject && RuleCatalog.RelaxedInTests.Contains(id))
            {
                continue;
            }

            string? where = LoweredAt(context, trees, id);
            if (where is not null)
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.RuleSeverity, Location.None, id, where));
            }
        }
    }

    private static string? LoweredAt(CompilationAnalysisContext context, SyntaxTree[] trees, string id)
    {
        bool mustBeExplicit = !id.StartsWith("CR", StringComparison.Ordinal);
        SyntaxTreeOptionsProvider? provider = context.Compilation.Options.SyntaxTreeOptionsProvider;
        if (context.Compilation.Options.SpecificDiagnosticOptions.TryGetValue(id, out ReportDiagnostic specific)
            && IsLowered(specific, mustBeExplicit))
        {
            return string.Empty;
        }

        if (provider is null)
        {
            return null;
        }

        if (provider.TryGetGlobalDiagnosticValue(id, context.CancellationToken, out ReportDiagnostic global)
            && IsLowered(global, mustBeExplicit))
        {
            return string.Empty;
        }

        foreach (SyntaxTree tree in trees)
        {
            if (provider.TryGetDiagnosticValue(tree, id, context.CancellationToken, out ReportDiagnostic value)
                && IsLowered(value, mustBeExplicit))
            {
                return " for '" + SourcePath.Normalize(tree.FilePath) + "'";
            }
        }

        return null;
    }

    private static bool IsLowered(ReportDiagnostic value, bool defaultCounts)
    {
        return value != ReportDiagnostic.Error && (value != ReportDiagnostic.Default || defaultCounts);
    }

    private static bool IsTestProject(AnalyzerConfigOptionsProvider provider)
    {
        return provider.GlobalOptions.TryGetValue("build_property.IsTestProject", out string? value)
            && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }
}
