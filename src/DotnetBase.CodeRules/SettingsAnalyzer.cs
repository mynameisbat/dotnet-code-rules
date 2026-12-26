using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotnetBase.CodeRules;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SettingsAnalyzer : DiagnosticAnalyzer
{
    private const string GeneratedCode = "generated_code";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.RuleSeverity,
        Descriptors.RuleSetting);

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

        ReportWeakenedSettings(context, trees);
    }

    private static void ReportWeakenedSettings(CompilationAnalysisContext context, SyntaxTree[] trees)
    {
        HashSet<string> reported = [];
        foreach (SyntaxTree tree in trees)
        {
            AnalyzerConfigOptions options = context.Options.AnalyzerConfigOptionsProvider.GetOptions(tree);
            string path = SourcePath.Normalize(tree.FilePath);
            foreach (KeyValuePair<string, string> shared in SharedOptions.All)
            {
                if (options.TryGetValue(shared.Key, out string? value) && SharedOptions.IsWeakened(shared, value))
                {
                    Report(shared.Key, value, path);
                }
            }

            if (options.TryGetValue(GeneratedCode, out string? generated)
                && string.Equals(generated, "true", StringComparison.OrdinalIgnoreCase)
                && !path.Contains("/Migrations/"))
            {
                Report(GeneratedCode, generated, path);
            }
        }

        void Report(string key, string value, string path)
        {
            if (reported.Add(key))
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.RuleSetting, Location.None, key, value, For(path)));
            }
        }
    }

    private static string For(string path)
    {
        return " for '" + path + "'";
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
                return For(SourcePath.Normalize(tree.FilePath));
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
