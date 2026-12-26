using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotnetBase.CodeRules;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ExceptionHandlingAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.EmptyCatch);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeCatch, SyntaxKind.CatchClause);
    }

    private static void AnalyzeCatch(SyntaxNodeAnalysisContext context)
    {
        var clause = (CatchClauseSyntax)context.Node;
        if (!SourcePath.IsGenerated(clause.SyntaxTree.FilePath) && IsEmpty(clause.Block) && CatchesEverything(context, clause))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.EmptyCatch, clause.CatchKeyword.GetLocation()));
        }
    }

    private static bool IsEmpty(BlockSyntax block)
    {
        return block.Statements.All(statement => statement is EmptyStatementSyntax || (statement is BlockSyntax inner && IsEmpty(inner)));
    }

    private static bool CatchesEverything(SyntaxNodeAnalysisContext context, CatchClauseSyntax clause)
    {
        if (clause.Filter is not null
            && context.SemanticModel.GetConstantValue(clause.Filter.FilterExpression, context.CancellationToken).Value is not true)
        {
            return false;
        }

        return clause.Declaration is null
            || context.SemanticModel.GetTypeInfo(clause.Declaration.Type, context.CancellationToken).Type is INamedTypeSymbol type
                && type.FullName() == "System.Exception";
    }
}
