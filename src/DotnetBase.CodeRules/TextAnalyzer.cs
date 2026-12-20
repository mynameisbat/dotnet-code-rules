using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace DotnetBase.CodeRules;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TextAnalyzer : DiagnosticAnalyzer
{
    private const int DefaultMaxLineLength = 140;

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.Comment,
        Descriptors.LineLength,
        Descriptors.NullForgiving,
        Descriptors.SuppressedRule,
        Descriptors.Region);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxTreeAction(AnalyzeTree);
        context.RegisterSyntaxNodeAction(AnalyzeNullForgiving, SyntaxKind.SuppressNullableWarningExpression);
        context.RegisterSyntaxNodeAction(AnalyzeAttribute, SyntaxKind.Attribute);
    }

    private static void AnalyzeTree(SyntaxTreeAnalysisContext context)
    {
        if (SourcePath.IsGenerated(context.Tree.FilePath))
        {
            return;
        }

        SyntaxNode root = context.Tree.GetRoot(context.CancellationToken);
        foreach (SyntaxTrivia trivia in root.DescendantTrivia(descendIntoTrivia: true))
        {
            if (IsComment(trivia))
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.Comment, trivia.GetLocation()));
            }
            else if (trivia.IsKind(SyntaxKind.DisabledTextTrivia))
            {
                ReportDisabledComments(context, trivia);
            }
        }

        foreach (SyntaxNode node in root.DescendantNodes(descendIntoTrivia: true))
        {
            if (node is RegionDirectiveTriviaSyntax)
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.Region, node.GetLocation()));
            }

            string? directive = SuppressingDirective(node);
            if (directive is not null)
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.SuppressedRule, node.GetLocation(), directive));
            }
        }

        int limit = MaxLineLength(context);
        SourceText text = context.Tree.GetText(context.CancellationToken);
        foreach (TextLine line in text.Lines)
        {
            if (line.Span.Length > limit)
            {
                Location location = Location.Create(context.Tree, line.Span);
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.LineLength, location, line.Span.Length, limit));
            }
        }
    }

    private static void ReportDisabledComments(SyntaxTreeAnalysisContext context, SyntaxTrivia disabled)
    {
        SyntaxTree parsed = CSharpSyntaxTree.ParseText(disabled.ToString());
        foreach (SyntaxTrivia trivia in parsed.GetRoot(context.CancellationToken).DescendantTrivia(descendIntoTrivia: true))
        {
            if (IsComment(trivia))
            {
                TextSpan span = new(disabled.SpanStart + trivia.Span.Start, trivia.Span.Length);
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.Comment, Location.Create(context.Tree, span)));
            }
        }
    }

    private static void AnalyzeNullForgiving(SyntaxNodeAnalysisContext context)
    {
        string assembly = context.Compilation.AssemblyName ?? string.Empty;
        if (assembly.EndsWith(".Tests", StringComparison.Ordinal) || SourcePath.IsGenerated(context.Node.SyntaxTree.FilePath))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.NullForgiving, context.Node.GetLocation()));
    }

    private static void AnalyzeAttribute(SyntaxNodeAnalysisContext context)
    {
        if (SourcePath.IsGenerated(context.Node.SyntaxTree.FilePath))
        {
            return;
        }

        var attribute = (AttributeSyntax)context.Node;
        string name = attribute.Name is QualifiedNameSyntax qualified ? qualified.Right.ToString() : attribute.Name.ToString();
        if (name is "SuppressMessage" or "SuppressMessageAttribute" or "UnconditionalSuppressMessage"
            or "UnconditionalSuppressMessageAttribute")
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.SuppressedRule, attribute.GetLocation(), name));
        }
    }

    private static string? SuppressingDirective(SyntaxNode node)
    {
        return node switch
        {
            PragmaWarningDirectiveTriviaSyntax pragma when pragma.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword)
                => "#pragma warning disable",
            NullableDirectiveTriviaSyntax nullable when nullable.SettingToken.IsKind(SyntaxKind.DisableKeyword)
                => "#nullable disable",
            _ => null,
        };
    }

    private static bool IsComment(SyntaxTrivia trivia)
    {
        return trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)
            || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia)
            || trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)
            || trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia);
    }

    private static int MaxLineLength(SyntaxTreeAnalysisContext context)
    {
        bool found = context.Options.AnalyzerConfigOptionsProvider.GetOptions(context.Tree)
            .TryGetValue("dotnet_base.max_line_length", out string? value);
        return found && int.TryParse(value, out int limit) && limit > 0 ? limit : DefaultMaxLineLength;
    }
}
