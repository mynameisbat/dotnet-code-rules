using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace DotnetBase.CodeRules;

internal sealed class QueryTrace(Compilation compilation)
{
    private const int MaxDepth = 24;

    private const int MaxBodies = 2;

    private static readonly string[] OrderMethods = ["OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending"];

    private static readonly string[] ResetsOrder =
    [
        "Distinct", "DistinctBy", "GroupBy", "Union", "UnionBy", "Concat", "Except", "ExceptBy", "Intersect", "IntersectBy",
    ];

    private static readonly string[] KeyNames = ["Id", "No"];

    private readonly HashSet<ILocalSymbol> _locals = new(SymbolEqualityComparer.Default);

    private int _depth;

    private int _bodies;

    public static bool IsQueryableMethod(IMethodSymbol method)
    {
        return method.ContainingType.FullName() == "System.Linq.Queryable";
    }

    public static IOperation? Receiver(IInvocationOperation call)
    {
        if (call.Instance is { } instance && instance.Type.IsQueryable())
        {
            return instance;
        }

        if (call.Arguments.Length > 0 && call.Arguments[0].Value.Type.IsQueryable())
        {
            return call.Arguments[0].Value;
        }

        return null;
    }

    public OrderVerdict Order(IOperation? operation)
    {
        return Resolve(operation, OrderOfLeaf, Merge, OrderVerdict.Skip);
    }

    public ChainFacts Facts(IOperation? operation)
    {
        return Resolve(operation, FactsOfLeaf, (left, right) => left | right, ChainFacts.None);
    }

    private static OrderVerdict Merge(OrderVerdict left, OrderVerdict right)
    {
        if (left == OrderVerdict.Bad || right == OrderVerdict.Bad)
        {
            return OrderVerdict.Bad;
        }

        return left == OrderVerdict.Ok || right == OrderVerdict.Ok ? OrderVerdict.Ok : OrderVerdict.Skip;
    }

    private static bool IsOrdering(IMethodSymbol method)
    {
        return Array.IndexOf(OrderMethods, method.Name) >= 0
            && (IsQueryableMethod(method) || method.ContainingType.Name == "QueryableExtensions");
    }

    private static OrderVerdict KeyVerdict(IInvocationOperation call)
    {
        foreach (IArgumentOperation argument in call.Arguments)
        {
            string? name = argument.Parameter?.Name;
            if (name == "propertyName")
            {
                return argument.Value.ConstantValue is { HasValue: true, Value: string text } && Array.IndexOf(KeyNames, text) >= 0
                    ? OrderVerdict.Ok
                    : OrderVerdict.Bad;
            }

            if (name == "keySelector")
            {
                return IsKeyLambda(argument.Value) ? OrderVerdict.Ok : OrderVerdict.Bad;
            }
        }

        return OrderVerdict.Bad;
    }

    private static bool IsKeyLambda(IOperation value)
    {
        foreach (IOperation inner in value.DescendantsAndSelf())
        {
            if (inner is IAnonymousFunctionOperation { Body.Operations.Length: > 0 } lambda
                && lambda.Body.Operations[0] is IReturnOperation { ReturnedValue: { } returned })
            {
                IOperation key = returned;
                while (key is IConversionOperation conversion)
                {
                    key = conversion.Operand;
                }

                string? member = key switch
                {
                    IPropertyReferenceOperation property => property.Property.Name,
                    IFieldReferenceOperation field => field.Field.Name,
                    _ => null,
                };
                return member is not null && Array.IndexOf(KeyNames, member) >= 0;
            }
        }

        return false;
    }

    private static List<ExpressionSyntax>? ReturnedExpressions(SyntaxNode declaration)
    {
        switch (declaration)
        {
            case MethodDeclarationSyntax method:
                return FromBody(method.ExpressionBody, method.Body);
            case LocalFunctionStatementSyntax local:
                return FromBody(local.ExpressionBody, local.Body);
            case PropertyDeclarationSyntax property:
                if (property.ExpressionBody is not null)
                {
                    return FromBody(property.ExpressionBody, null);
                }

                foreach (AccessorDeclarationSyntax accessor in property.AccessorList?.Accessors ?? default)
                {
                    if (accessor.IsKind(SyntaxKind.GetAccessorDeclaration))
                    {
                        return FromBody(accessor.ExpressionBody, accessor.Body);
                    }
                }

                return null;
            default:
                return null;
        }
    }

    private static List<ExpressionSyntax>? FromBody(ArrowExpressionClauseSyntax? arrow, BlockSyntax? block)
    {
        if (arrow is not null)
        {
            return [arrow.Expression];
        }

        if (block is null)
        {
            return null;
        }

        List<ExpressionSyntax> found = [];
        foreach (SyntaxNode node in block.DescendantNodes(IsOwnScope))
        {
            if (node is ReturnStatementSyntax { Expression: { } expression })
            {
                found.Add(expression);
            }
        }

        return found;
    }

    private static bool IsOwnScope(SyntaxNode node)
    {
        return node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);
    }

    private static bool IsUnconditional(SyntaxNode scope, AssignmentExpressionSyntax assignment, SyntaxNode reference)
    {
        if (assignment.Parent is not ExpressionStatementSyntax)
        {
            return false;
        }

        SyntaxNode? common = LowestCommonContainer(scope, assignment, reference);
        if (common is not (BlockSyntax or SwitchSectionSyntax or CompilationUnitSyntax))
        {
            return false;
        }

        for (SyntaxNode? current = assignment.Parent; current is not null && current != common; current = current.Parent)
        {
            if (current is not (ExpressionStatementSyntax or BlockSyntax or GlobalStatementSyntax))
            {
                return false;
            }
        }

        return true;
    }

    private static SyntaxNode? LowestCommonContainer(SyntaxNode scope, SyntaxNode first, SyntaxNode second)
    {
        HashSet<SyntaxNode> ancestors = [];
        for (SyntaxNode? current = first; current is not null; current = current.Parent)
        {
            _ = ancestors.Add(current);
            if (current == scope)
            {
                break;
            }
        }

        for (SyntaxNode? current = second; current is not null; current = current.Parent)
        {
            if (ancestors.Contains(current))
            {
                return current;
            }
        }

        return null;
    }

    private static bool ReferencesLocal(ExpressionSyntax expression, ILocalSymbol local, SemanticModel model)
    {
        foreach (IdentifierNameSyntax identifier in expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
        {
            if (SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(identifier).Symbol, local))
            {
                return true;
            }
        }

        return false;
    }

    private T Resolve<T>(IOperation? operation, Func<IOperation, T> leaf, Func<T, T, T> merge, T none)
    {
        if (operation is null || _depth >= MaxDepth)
        {
            return none;
        }

        _depth++;
        try
        {
            return ResolveCore(operation, leaf, merge, none);
        }
        finally
        {
            _depth--;
        }
    }

    private T ResolveCore<T>(IOperation operation, Func<IOperation, T> leaf, Func<T, T, T> merge, T none)
    {
        switch (operation)
        {
            case IConversionOperation conversion:
                return Resolve(conversion.Operand, leaf, merge, none);
            case IParenthesizedOperation parenthesized:
                return Resolve(parenthesized.Operand, leaf, merge, none);
            case ISwitchExpressionOperation choice:
                T result = none;
                foreach (ISwitchExpressionArmOperation arm in choice.Arms)
                {
                    result = merge(result, Resolve(arm.Value, leaf, merge, none));
                }

                return result;
            case IConditionalOperation conditional:
                return merge(Resolve(conditional.WhenTrue, leaf, merge, none), Resolve(conditional.WhenFalse, leaf, merge, none));
            case ICoalesceOperation coalesce:
                return merge(Resolve(coalesce.Value, leaf, merge, none), Resolve(coalesce.WhenNull, leaf, merge, none));
            case ITranslatedQueryOperation query:
                return Resolve(query.Operation, leaf, merge, none);
            case IThrowOperation:
                return none;
            case ILocalReferenceOperation local:
                return ResolveLocal(local.Local, local.Syntax, leaf, merge, none);
            default:
                return leaf(operation);
        }
    }

    private T ResolveLocal<T>(
        ILocalSymbol local, SyntaxNode referenceSyntax, Func<IOperation, T> leaf, Func<T, T, T> merge, T none)
    {
        if (!_locals.Add(local))
        {
            return none;
        }

        try
        {
            T result = none;
            foreach (SyntaxReference reference in local.DeclaringSyntaxReferences)
            {
                if (reference.GetSyntax() is not VariableDeclaratorSyntax declarator)
                {
                    continue;
                }

                SemanticModel model = compilation.GetSemanticModel(declarator.SyntaxTree);
                if (declarator.Initializer is { } initializer)
                {
                    result = merge(result, Resolve(model.GetOperation(initializer.Value), leaf, merge, none));
                }

                SyntaxNode? scope = declarator.Ancestors().FirstOrDefault(
                    node => node is BlockSyntax or SwitchSectionSyntax or MemberDeclarationSyntax or CompilationUnitSyntax);
                if (scope is null)
                {
                    continue;
                }

                foreach (AssignmentExpressionSyntax assignment in scope.DescendantNodes().OfType<AssignmentExpressionSyntax>())
                {
                    if (assignment.SpanStart >= referenceSyntax.SpanStart
                        || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
                        || assignment.Left is not IdentifierNameSyntax
                        || !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(assignment.Left).Symbol, local))
                    {
                        continue;
                    }

                    T rhs = Resolve(model.GetOperation(assignment.Right), leaf, merge, none);
                    if (IsUnconditional(scope, assignment, referenceSyntax))
                    {
                        if (!EqualityComparer<T>.Default.Equals(rhs, none) || !ReferencesLocal(assignment.Right, local, model))
                        {
                            result = rhs;
                        }
                    }
                    else
                    {
                        result = merge(result, rhs);
                    }
                }
            }

            return result;
        }
        finally
        {
            _locals.Remove(local);
        }
    }

    private OrderVerdict OrderOfLeaf(IOperation leaf)
    {
        return leaf switch
        {
            IInvocationOperation call => OrderOfCall(call),
            IPropertyReferenceOperation property => OrderOfBody(property.Property) ?? OrderVerdict.Bad,
            _ => OrderVerdict.Skip,
        };
    }

    private OrderVerdict OrderOfCall(IInvocationOperation call)
    {
        IMethodSymbol method = call.TargetMethod;
        if (IsOrdering(method))
        {
            return KeyVerdict(call);
        }

        if (IsQueryableMethod(method) && Array.IndexOf(ResetsOrder, method.Name) >= 0)
        {
            return OrderVerdict.Bad;
        }

        OrderVerdict? body = OrderOfBody(method);
        if (body is { } known && known != OrderVerdict.Skip)
        {
            return known;
        }

        IOperation? receiver = Receiver(call);
        if (receiver is not null)
        {
            return Order(receiver);
        }

        return body is null ? OrderVerdict.Bad : OrderVerdict.Skip;
    }

    private OrderVerdict? OrderOfBody(ISymbol symbol)
    {
        List<ExpressionSyntax>? returned = null;
        SemanticModel? model = null;
        foreach (SyntaxReference reference in symbol.OriginalDefinition.DeclaringSyntaxReferences)
        {
            returned = ReturnedExpressions(reference.GetSyntax());
            if (returned is not null)
            {
                model = compilation.GetSemanticModel(reference.SyntaxTree);
                break;
            }
        }

        if (returned is null || model is null)
        {
            return null;
        }

        if (_bodies >= MaxBodies)
        {
            return OrderVerdict.Skip;
        }

        _bodies++;
        try
        {
            OrderVerdict result = OrderVerdict.Skip;
            foreach (ExpressionSyntax expression in returned)
            {
                result = Merge(result, Order(model.GetOperation(expression)));
            }

            return result;
        }
        finally
        {
            _bodies--;
        }
    }

    private ChainFacts FactsOfLeaf(IOperation leaf)
    {
        if (leaf is not IInvocationOperation call)
        {
            return ChainFacts.None;
        }

        IMethodSymbol method = call.TargetMethod;
        ChainFacts own = ChainFacts.None;
        if (IsQueryableMethod(method) && method.Name is "Skip" or "Take")
        {
            own |= ChainFacts.Paged;
        }

        if (method.Name == "AsTracking")
        {
            own |= ChainFacts.Tracked;
        }

        IOperation? receiver = Receiver(call);
        if (receiver is null || receiver.Type.ElementType() is not { } element || !element.IsOrDerivesFrom("BaseEntity"))
        {
            return own;
        }

        return own | Facts(receiver);
    }
}
