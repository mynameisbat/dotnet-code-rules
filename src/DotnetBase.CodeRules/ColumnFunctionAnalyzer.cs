using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace DotnetBase.CodeRules;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ColumnFunctionAnalyzer : DiagnosticAnalyzer
{
    private static readonly string[] QueryMethods =
    [
        "Where", "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending", "Join", "GroupJoin", "GroupBy", "SkipWhile", "TakeWhile",
        "Any", "All", "Count", "LongCount", "First", "FirstOrDefault", "Single", "SingleOrDefault", "Last", "LastOrDefault",
        "AnyAsync", "AllAsync", "CountAsync", "LongCountAsync", "FirstAsync", "FirstOrDefaultAsync", "SingleAsync",
        "SingleOrDefaultAsync", "LastAsync", "LastOrDefaultAsync",
    ];

    private static readonly string[] Selectors = ["predicate", "keySelector", "outerKeySelector", "innerKeySelector"];

    private static readonly string[] StringMethods =
    [
        "ToLower", "ToUpper", "ToLowerInvariant", "ToUpperInvariant", "Trim", "TrimStart", "TrimEnd", "Substring", "ToString",
        "Replace", "Contains", "StartsWith", "EndsWith", "IndexOf",
    ];

    private static readonly string[] DateParts =
    [
        "Date", "Year", "Month", "Day", "Hour", "Minute", "Second", "DayOfWeek", "DayOfYear", "TimeOfDay",
    ];

    private static readonly string[] DateTypes = ["DateTime", "DateTimeOffset", "DateOnly", "TimeOnly"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.ColumnFunction);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(Analyze, OperationKind.Invocation, OperationKind.PropertyReference);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        IOperation operation = context.Operation;
        if (SourcePath.IsGenerated(operation.Syntax.SyntaxTree.FilePath))
        {
            return;
        }

        string? name = Name(operation, out IOperation[] receivers);
        if (name is null)
        {
            return;
        }

        HashSet<IParameterSymbol> columns = [];
        if (!InsideQueryLambda(operation, columns))
        {
            return;
        }

        foreach (IOperation receiver in receivers)
        {
            if (IsColumn(receiver, columns))
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.ColumnFunction, operation.Syntax.GetLocation(), name));
                return;
            }
        }
    }

    private static string? Name(IOperation operation, out IOperation[] receivers)
    {
        receivers = [];
        if (operation is IPropertyReferenceOperation { Instance: { } instance } property)
        {
            INamedTypeSymbol owner = property.Property.ContainingType;
            if (Array.IndexOf(DateTypes, owner.Name) >= 0 && owner.ContainingNamespace.ToDisplayString() == "System"
                && Array.IndexOf(DateParts, property.Property.Name) >= 0)
            {
                receivers = [instance];
                return owner.Name + "." + property.Property.Name;
            }

            return null;
        }

        if (operation is not IInvocationOperation call)
        {
            return null;
        }

        IMethodSymbol method = call.TargetMethod;
        bool isString = method.ContainingType.SpecialType == SpecialType.System_String;
        bool matches = (isString && Array.IndexOf(StringMethods, method.Name) >= 0)
            || (isString && method.Name == "Equals" && TakesComparison(method))
            || (method.Name == "ToString" && !method.IsStatic && method.Parameters.Length <= 1);
        if (!matches)
        {
            return null;
        }

        receivers = call.Instance is { } self ? [self] : [.. call.Arguments.Take(2).Select(a => a.Value)];
        return method.ContainingType.Name + "." + method.Name;
    }

    private static bool TakesComparison(IMethodSymbol method)
    {
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (parameter.Type.Name == "StringComparison")
            {
                return true;
            }
        }

        return false;
    }

    private static bool InsideQueryLambda(IOperation operation, HashSet<IParameterSymbol> columns)
    {
        for (IOperation? current = operation.Parent; current is not null; current = current.Parent)
        {
            if (current is not IAnonymousFunctionOperation lambda)
            {
                continue;
            }

            foreach (IParameterSymbol parameter in lambda.Symbol.Parameters)
            {
                columns.Add(parameter);
            }

            if (IsQueryArgument(lambda))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsQueryArgument(IAnonymousFunctionOperation lambda)
    {
        IOperation? current = lambda.Parent;
        while (current is IConversionOperation or IDelegateCreationOperation)
        {
            current = current.Parent;
        }

        if (current is not IArgumentOperation { Parent: IInvocationOperation call } argument)
        {
            return false;
        }

        IMethodSymbol method = call.TargetMethod;
        string owner = method.ContainingType.FullName();
        bool queryOwner = owner is "System.Linq.Queryable" or "Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions";
        return queryOwner
            && Array.IndexOf(QueryMethods, method.Name) >= 0
            && argument.Parameter is { } parameter
            && Array.IndexOf(Selectors, parameter.Name) >= 0
            && parameter.Type.Name == "Expression";
    }

    private static bool IsColumn(IOperation? operation, HashSet<IParameterSymbol> columns)
    {
        IOperation? current = operation;
        while (current is not null)
        {
            switch (current)
            {
                case IParameterReferenceOperation reference:
                    return columns.Contains(reference.Parameter);
                case IConversionOperation conversion:
                    current = conversion.Operand;
                    break;
                case IParenthesizedOperation parenthesized:
                    current = parenthesized.Operand;
                    break;
                case IPropertyReferenceOperation property:
                    current = property.Instance;
                    break;
                case IFieldReferenceOperation field:
                    current = field.Instance;
                    break;
                case IInvocationOperation call:
                    current = call.Instance ?? call.Arguments.FirstOrDefault()?.Value;
                    break;
                case IBinaryOperation binary:
                    return IsColumn(binary.LeftOperand, columns) || IsColumn(binary.RightOperand, columns);
                case IUnaryOperation unary:
                    current = unary.Operand;
                    break;
                default:
                    return false;
            }
        }

        return false;
    }
}
