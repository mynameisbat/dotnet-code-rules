using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace DotnetBase.CodeRules;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PagingAnalyzer : DiagnosticAnalyzer
{
    private const string EntityBase = "BaseEntity";

    private static readonly string[] SaveMethods = ["SaveChanges", "SaveChangesAsync", "SaveAsync"];

    private static readonly string[] Materializers = ["ToList", "ToListAsync", "ToArray", "ToArrayAsync", "AsAsyncEnumerable"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.PagingOrder,
        Descriptors.PagedEntities);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        IInvocationOperation invocation = (IInvocationOperation)context.Operation;
        if (SourcePath.IsGenerated(invocation.Syntax.SyntaxTree.FilePath))
        {
            return;
        }

        IMethodSymbol method = invocation.TargetMethod;
        bool page = method.Name == "PageAsync" && method.ContainingType.Name == "PaginationExtensions";
        bool slice = QueryTrace.IsQueryableMethod(method) && method.Name is "Skip" or "Take";
        QueryTrace trace = new(context.Compilation);
        if ((page || slice) && !IsSliceOfSlice(invocation))
        {
            IOperation? source = QueryTrace.Receiver(invocation);
            if (trace.Order(source) == OrderVerdict.Bad)
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.PagingOrder, invocation.Syntax.GetLocation(), method.Name));
            }
        }

        if ((page && PagesEntities(method)) || IsMaterializer(invocation, trace))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.PagedEntities, invocation.Syntax.GetLocation(), method.Name));
        }
    }

    private static bool IsSliceOfSlice(IInvocationOperation invocation)
    {
        if (invocation.TargetMethod.Name != "Take")
        {
            return false;
        }

        IOperation? source = QueryTrace.Receiver(invocation);
        while (source is IConversionOperation conversion)
        {
            source = conversion.Operand;
        }

        return source is IInvocationOperation { TargetMethod.Name: "Skip" } inner && QueryTrace.IsQueryableMethod(inner.TargetMethod);
    }

    private static bool PagesEntities(IMethodSymbol method)
    {
        return method.ReturnType.UnwrapTask() is INamedTypeSymbol { TypeArguments.Length: 1 } paged
            && paged.TypeArguments[0].IsOrDerivesFrom(EntityBase);
    }

    private static bool IsMaterializer(IInvocationOperation invocation, QueryTrace trace)
    {
        if (Array.IndexOf(Materializers, invocation.TargetMethod.Name) < 0)
        {
            return false;
        }

        IOperation? source = QueryTrace.Receiver(invocation) ?? invocation.Arguments.FirstOrDefault()?.Value;
        if (source is null || !source.Type.ElementType().IsOrDerivesFrom(EntityBase))
        {
            return false;
        }

        ChainFacts facts = trace.Facts(source);
        return facts.HasFlag(ChainFacts.Paged) && !(facts.HasFlag(ChainFacts.Tracked) && SavesInSameMember(invocation));
    }

    private static bool SavesInSameMember(IInvocationOperation invocation)
    {
        SemanticModel? model = invocation.SemanticModel;
        MemberDeclarationSyntax? member = invocation.Syntax.FirstAncestorOrSelf<MemberDeclarationSyntax>();
        if (model is null || member is null)
        {
            return false;
        }

        foreach (InvocationExpressionSyntax call in member.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (model.GetSymbolInfo(call).Symbol is IMethodSymbol { } saved && IsSave(saved))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSave(IMethodSymbol method)
    {
        return Array.IndexOf(SaveMethods, method.Name) >= 0
            && (method.ContainingType.IsOrDerivesFrom("DbContext") || method.ContainingType.Name is "IUnitOfWork" or "UnitOfWork");
    }
}
