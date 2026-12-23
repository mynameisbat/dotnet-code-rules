using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace DotnetBase.CodeRules;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DataAccessAnalyzer : DiagnosticAnalyzer
{
    private const string EntityBase = "BaseEntity";

    private static readonly string[] DataOwners = ["IUnitOfWork", "UnitOfWork", "IRepository", "Repository"];

    private static readonly string[] TrackingOnly = ["AddAsync", "AddRangeAsync"];

    private static readonly string[] SyncTerminals =
    [
        "ToList", "ToArray", "ToDictionary", "First", "FirstOrDefault", "Single", "SingleOrDefault", "Last", "LastOrDefault",
        "Any", "All", "Count", "LongCount", "Sum", "Max", "Min", "Average", "Contains", "ElementAt", "ElementAtOrDefault",
    ];

    private static readonly string[] Materializers = ["ToList", "ToListAsync", "ToArray", "ToArrayAsync"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.Navigation,
        Descriptors.Include,
        Descriptors.QueryInLoop,
        Descriptors.MaterializedCount);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        context.RegisterSyntaxNodeAction(AnalyzeCount, SyntaxKind.SimpleMemberAccessExpression);
    }

    private static void AnalyzeProperty(SymbolAnalysisContext context)
    {
        IPropertySymbol property = (IPropertySymbol)context.Symbol;
        if (!property.ContainingType.IsOrDerivesFrom(EntityBase) || !PointsToEntity(property.Type))
        {
            return;
        }

        foreach (Location location in property.Locations)
        {
            if (SourcePath.IsGenerated(location.SourceTree?.FilePath ?? string.Empty))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.Navigation, location, property.Name));
        }
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        IInvocationOperation invocation = (IInvocationOperation)context.Operation;
        IMethodSymbol method = invocation.TargetMethod;
        if (SourcePath.IsGenerated(invocation.Syntax.SyntaxTree.FilePath))
        {
            return;
        }

        if (method.Name is "Include" or "ThenInclude" && method.ContainingType.Name == "EntityFrameworkQueryableExtensions")
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.Include, invocation.Syntax.GetLocation(), method.Name));
        }

        if (IsDatabaseCall(invocation) && IsInsideItemLoop(invocation.Syntax))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.QueryInLoop, invocation.Syntax.GetLocation(), method.Name));
        }
    }

    private static void AnalyzeCount(SyntaxNodeAnalysisContext context)
    {
        MemberAccessExpressionSyntax access = (MemberAccessExpressionSyntax)context.Node;
        if (SourcePath.IsGenerated(access.SyntaxTree.FilePath))
        {
            return;
        }

        if (access.Name.Identifier.Text is not ("Count" or "LongCount" or "Length"))
        {
            return;
        }

        ExpressionSyntax target = access.Expression;
        while (target is ParenthesizedExpressionSyntax or AwaitExpressionSyntax)
        {
            target = target is ParenthesizedExpressionSyntax wrapped ? wrapped.Expression : ((AwaitExpressionSyntax)target).Expression;
        }

        if (target is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax call } invocation
            && Array.IndexOf(Materializers, call.Name.Identifier.Text) >= 0
            && IsQueryableMaterializer(context.SemanticModel, invocation))
        {
            string name = call.Name.Identifier.Text + "()." + access.Name.Identifier.Text;
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.MaterializedCount, access.GetLocation(), name));
        }
    }

    private static bool IsQueryableMaterializer(SemanticModel model, InvocationExpressionSyntax call)
    {
        if (model.GetOperation(call) is not IInvocationOperation invocation)
        {
            return false;
        }

        IOperation? receiver = invocation.Instance ?? invocation.Arguments.FirstOrDefault()?.Value;
        while (receiver is IConversionOperation conversion)
        {
            receiver = conversion.Operand;
        }

        return receiver?.Type.IsQueryable() == true;
    }

    private static bool PointsToEntity(ITypeSymbol type)
    {
        if (type.IsOrDerivesFrom(EntityBase))
        {
            return true;
        }

        if (type is INamedTypeSymbol { IsGenericType: true } generic)
        {
            foreach (ITypeSymbol argument in generic.TypeArguments)
            {
                if (argument.IsOrDerivesFrom(EntityBase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsDatabaseCall(IInvocationOperation invocation)
    {
        IMethodSymbol method = invocation.TargetMethod;
        if (Array.IndexOf(TrackingOnly, method.Name) >= 0)
        {
            return false;
        }

        string space = method.ContainingType.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        bool owned = space.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || Array.IndexOf(DataOwners, method.ContainingType.Name) >= 0;
        if (method.ReturnType.Name is "Task" or "ValueTask")
        {
            return owned;
        }

        if (method.Name == "SaveChanges")
        {
            return owned;
        }

        return Array.IndexOf(SyncTerminals, method.Name) >= 0 && IsQueryableTerminal(invocation);
    }

    private static bool IsQueryableTerminal(IInvocationOperation invocation)
    {
        string owner = invocation.TargetMethod.ContainingType.FullName();
        if (owner == "System.Linq.Queryable")
        {
            return true;
        }

        if (owner != "System.Linq.Enumerable" || invocation.Arguments.Length == 0)
        {
            return false;
        }

        IOperation receiver = invocation.Arguments[0].Value;
        while (receiver is IConversionOperation conversion)
        {
            receiver = conversion.Operand;
        }

        return receiver.Type.IsQueryable();
    }

    private static bool IsInsideItemLoop(SyntaxNode node)
    {
        for (SyntaxNode? current = node.Parent; current is not null; current = current.Parent)
        {
            if (current is MemberDeclarationSyntax or LocalFunctionStatementSyntax)
            {
                return IsFannedOut(node);
            }

            if (current is CommonForEachStatementSyntax each && each.Statement.Span.Contains(node.Span))
            {
                return !IsChunked(each.Expression);
            }

            if (current is ForStatementSyntax loop && loop.Statement.Span.Contains(node.Span))
            {
                return true;
            }

            if (current is WhileStatementSyntax whileLoop && whileLoop.Statement.Span.Contains(node.Span))
            {
                return true;
            }

            if (current is DoStatementSyntax doLoop && doLoop.Statement.Span.Contains(node.Span))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsChunked(ExpressionSyntax expression)
    {
        ExpressionSyntax current = expression;
        while (current is ParenthesizedExpressionSyntax wrapped)
        {
            current = wrapped.Expression;
        }

        return current is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "Chunk" } };
    }

    private static bool IsFannedOut(SyntaxNode node)
    {
        InvocationExpressionSyntax? select = EnclosingSelect(node);
        if (select is null)
        {
            return false;
        }

        SyntaxNode flow = select;
        while (flow.Parent is MemberAccessExpressionSyntax { Name.Identifier.Text: "ToList" or "ToArray" } access
            && access.Parent is InvocationExpressionSyntax materialized)
        {
            flow = materialized;
        }

        if (flow.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax outer })
        {
            return IsWhenCall(outer);
        }

        if (flow.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator })
        {
            return IsAwaitedAsGroup(declarator);
        }

        return false;
    }

    private static InvocationExpressionSyntax? EnclosingSelect(SyntaxNode node)
    {
        for (SyntaxNode? current = node.Parent; current is not null; current = current.Parent)
        {
            if (current is MemberDeclarationSyntax or LocalFunctionStatementSyntax)
            {
                return null;
            }

            if (current is AnonymousFunctionExpressionSyntax
                && current.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call }
                && call.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "Select" })
            {
                return call;
            }
        }

        return null;
    }

    private static bool IsWhenCall(InvocationExpressionSyntax call)
    {
        return call.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: "WhenAll" or "WhenAny" } access
            && access.Expression.ToString().EndsWith("Task", StringComparison.Ordinal);
    }

    private static bool IsAwaitedAsGroup(VariableDeclaratorSyntax declarator)
    {
        SyntaxNode? scope = declarator.FirstAncestorOrSelf<BlockSyntax>();
        if (scope is null)
        {
            return false;
        }

        foreach (InvocationExpressionSyntax call in scope.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (!IsWhenCall(call))
            {
                continue;
            }

            foreach (ArgumentSyntax argument in call.ArgumentList.Arguments)
            {
                if (argument.Expression is IdentifierNameSyntax name && name.Identifier.Text == declarator.Identifier.Text)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
