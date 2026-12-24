using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace DotnetBase.CodeRules;

internal sealed class SequenceOrigin(Compilation compilation)
{
    private const int MaxDepth = 24;

    private const int MaxBodies = 4;

    private static readonly string[] Pipelines =
    [
        "Enumerable", "AsyncEnumerable", "ParallelEnumerable", "EntityFrameworkQueryableExtensions",
    ];

    private static readonly string[] LazyResults =
    [
        "IEnumerable", "IOrderedEnumerable", "IAsyncEnumerable", "IOrderedAsyncEnumerable", "ParallelQuery", "OrderedParallelQuery",
    ];

    private static readonly string[] Materializers =
    [
        "ToList", "ToListAsync", "ToArray", "ToArrayAsync", "ToHashSet", "ToHashSetAsync", "ToDictionary", "ToDictionaryAsync",
        "ToLookup", "ToLookupAsync",
    ];

    private static readonly string[] Collections =
    [
        "System.Collections.ICollection", "System.Collections.Generic.ICollection`1",
        "System.Collections.Generic.IReadOnlyCollection`1",
    ];

    private readonly HashSet<(SyntaxNode, Frame?)> _values = [];

    private int _depth;

    private enum Origin
    {
        Unproven,
        Memory,
        Unknown,
    }

    public bool IsInMemory(IInvocationOperation materializer)
    {
        IOperation? source = materializer.Instance ?? materializer.Arguments.FirstOrDefault()?.Value;
        return IsOutsideSequences(materializer.TargetMethod, source) || Trace(source, null) == Origin.Memory;
    }

    private static bool IsOutsideSequences(IMethodSymbol method, IOperation? source)
    {
        string space = method.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        return source?.Type is { } type && !IsSequence(type)
            && method.DeclaringSyntaxReferences.Length == 0
            && (space == "System" || space.StartsWith("System.", StringComparison.Ordinal));
    }

    private static bool IsSequence(ITypeSymbol type)
    {
        return IsSequenceContract(type) || type.AllInterfaces.Any(IsSequenceContract);
    }

    private static bool IsSequenceContract(ITypeSymbol type)
    {
        return type.SpecialType == SpecialType.System_Collections_IEnumerable || Array.IndexOf(LazyResults, type.Name) >= 0;
    }

    private static bool IsMaterialized(ITypeSymbol type)
    {
        return type is IArrayTypeSymbol
            || type.SpecialType == SpecialType.System_String
            || IsCollectionContract(type)
            || type.AllInterfaces.Any(IsCollectionContract);
    }

    private static bool IsCollectionContract(ITypeSymbol type)
    {
        return Array.IndexOf(Collections, type.OriginalDefinition.FullName()) >= 0;
    }

    private static bool IsLibraryLinq(IMethodSymbol method)
    {
        return method.DeclaringSyntaxReferences.Length == 0
            && method.ContainingNamespace?.ToDisplayString() is "System.Linq" or "Microsoft.EntityFrameworkCore"
            && Array.IndexOf(Pipelines, method.ContainingType.Name) >= 0;
    }

    private static Origin Join(Origin left, Origin right)
    {
        return left > right ? left : right;
    }

    private static IOperation? ConditionalSource(IOperation operation)
    {
        for (IOperation current = operation; current.Parent is { } parent; current = parent)
        {
            if (parent is IConditionalAccessOperation access && access.WhenNotNull == current)
            {
                return access.Operation;
            }
        }

        return null;
    }

    private static IEnumerable<IOperation> Returned(IAnonymousFunctionOperation lambda)
    {
        foreach (IReturnOperation returned in lambda.Body.Descendants().OfType<IReturnOperation>())
        {
            IOperation? owner = returned.Parent;
            while (owner is not (null or IAnonymousFunctionOperation or ILocalFunctionOperation))
            {
                owner = owner.Parent;
            }

            if (owner == lambda && returned.ReturnedValue is { } value)
            {
                yield return value;
            }
        }
    }

    private Origin Trace(IOperation? operation, Frame? frame)
    {
        if (operation is null || _depth >= MaxDepth || operation.Type.IsQueryable())
        {
            return Origin.Unknown;
        }

        if (operation.ConstantValue is { HasValue: true, Value: null })
        {
            return Origin.Unproven;
        }

        if (operation.Type is { } type && IsMaterialized(type))
        {
            return Origin.Memory;
        }

        _depth++;
        try
        {
            return TraceCore(operation, frame);
        }
        finally
        {
            _depth--;
        }
    }

    private Origin TraceCore(IOperation operation, Frame? frame)
    {
        switch (operation)
        {
            case IConversionOperation { OperatorMethod: null } conversion:
                return Trace(conversion.Operand, frame);
            case IParenthesizedOperation parenthesized:
                return Trace(parenthesized.Operand, frame);
            case IAwaitOperation awaited:
                return Trace(awaited.Operation, frame);
            case ITranslatedQueryOperation query:
                return Trace(query.Operation, frame);
            case ICollectionExpressionOperation:
                return Origin.Memory;
            case IThrowOperation:
                return Origin.Unproven;
            case ISwitchExpressionOperation choice:
                return TraceAll(choice.Arms.Select(arm => arm.Value), frame);
            case IConditionalOperation { WhenFalse: { } otherwise } conditional:
                return Join(Trace(conditional.WhenTrue, frame), Trace(otherwise, frame));
            case ICoalesceOperation coalesce:
                return Join(Trace(coalesce.Value, frame), Trace(coalesce.WhenNull, frame));
            case IConditionalAccessOperation access:
                return Trace(access.WhenNotNull, frame);
            case IConditionalAccessInstanceOperation instance:
                return Trace(ConditionalSource(instance), frame);
            case ILocalReferenceOperation local:
                return TraceLocal(local.Local, local.Syntax, frame);
            case IParameterReferenceOperation parameter:
                return TraceParameter(parameter.Parameter, frame);
            case IPropertyReferenceOperation property:
                return TraceBody(property.Property, new Frame(frame, new(SymbolEqualityComparer.Default)));
            case IInvocationOperation call:
                return TraceCall(call, frame);
            default:
                return Origin.Unknown;
        }
    }

    private Origin TraceAll(IEnumerable<IOperation> operations, Frame? frame)
    {
        Origin result = Origin.Unproven;
        foreach (IOperation operation in operations)
        {
            result = Join(result, Trace(operation, frame));
        }

        return result;
    }

    private Origin TraceParameter(IParameterSymbol parameter, Frame? frame)
    {
        if (frame is null || !frame.Arguments.TryGetValue(parameter, out IOperation? passed)
            || LocalFlow.IsReassigned(compilation, parameter))
        {
            return Origin.Unknown;
        }

        return Trace(passed, frame.Caller);
    }

    private Origin TraceCall(IInvocationOperation call, Frame? frame)
    {
        IMethodSymbol method = call.TargetMethod;
        if (IsLibraryLinq(method))
        {
            if (Array.IndexOf(Materializers, method.Name) >= 0)
            {
                return Origin.Memory;
            }

            return Array.IndexOf(LazyResults, method.ReturnType.Name) >= 0 ? TracePipeline(call, frame) : Origin.Unknown;
        }

        Dictionary<IParameterSymbol, IOperation> arguments = new(SymbolEqualityComparer.Default);
        foreach (IArgumentOperation argument in call.Arguments)
        {
            if (argument.Parameter is { } parameter)
            {
                arguments[parameter.OriginalDefinition] = argument.Value;
            }
        }

        return TraceBody(method, new Frame(frame, arguments));
    }

    private Origin TracePipeline(IInvocationOperation call, Frame? frame)
    {
        List<IOperation> sources = [];
        if (call.Instance is { } instance)
        {
            sources.Add(instance);
        }

        Origin selected = Origin.Unproven;
        foreach (IArgumentOperation argument in call.Arguments)
        {
            if (argument.Parameter is not { } parameter)
            {
                continue;
            }

            if (IsSequence(parameter.OriginalDefinition.Type))
            {
                sources.Add(argument.Value);
            }
            else if (call.TargetMethod.Name == "SelectMany" && parameter.Name != "resultSelector")
            {
                selected = Join(selected, TraceSelector(argument.Value, frame));
            }
        }

        return Join(selected, sources.Count == 0 ? Origin.Memory : TraceAll(sources, frame));
    }

    private Origin TraceSelector(IOperation selector, Frame? frame)
    {
        return selector switch
        {
            IDelegateCreationOperation { Target: IAnonymousFunctionOperation lambda } => TraceAll(Returned(lambda), frame),
            IDelegateCreationOperation { Target: IMethodReferenceOperation reference } =>
                TraceBody(reference.Method, new Frame(frame, new(SymbolEqualityComparer.Default))),
            _ => Origin.Unknown,
        };
    }

    private Origin TraceBody(ISymbol symbol, Frame frame)
    {
        bool overridable = !symbol.ContainingType.IsSealed && (symbol.IsVirtual || (symbol.IsOverride && !symbol.IsSealed));
        if (frame.Level > MaxBodies || overridable)
        {
            return Origin.Unknown;
        }

        foreach (SyntaxReference reference in symbol.OriginalDefinition.DeclaringSyntaxReferences)
        {
            if (QueryTrace.ReturnedExpressions(reference.GetSyntax()) is not { Count: > 0 } returned)
            {
                continue;
            }

            SemanticModel model = compilation.GetSemanticModel(reference.SyntaxTree);
            return TraceAll(returned.Select(expression => model.GetOperation(expression)).OfType<IOperation>(), frame);
        }

        return Origin.Unknown;
    }

    private Origin TraceLocal(ILocalSymbol local, SyntaxNode reference, Frame? frame)
    {
        List<ExpressionSyntax> values = LocalFlow.ReachingValues(compilation, local, reference);
        if (values.Count == 0 || LocalFlow.IsWrittenOpaquely(compilation, local))
        {
            return Origin.Unknown;
        }

        Origin result = Origin.Unproven;
        foreach (ExpressionSyntax value in values)
        {
            if (!_values.Add((value, frame)))
            {
                continue;
            }

            int depth = _depth;
            _depth = 0;
            SemanticModel model = compilation.GetSemanticModel(value.SyntaxTree);
            result = Join(result, Trace(model.GetOperation(value), frame));
            _depth = depth;
        }

        return result;
    }

    private sealed class Frame(Frame? caller, Dictionary<IParameterSymbol, IOperation> arguments)
    {
        public Frame? Caller { get; } = caller;

        public Dictionary<IParameterSymbol, IOperation> Arguments { get; } = arguments;

        public int Level { get; } = caller is null ? 1 : caller.Level + 1;
    }
}
