using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace DotnetBase.CodeRules;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ContextBoundaryAnalyzer : DiagnosticAnalyzer
{
    private const int MaxDepth = 6;

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Descriptors.ContextBoundary);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(Start);
    }

    private static void Start(CompilationStartAnalysisContext context)
    {
        string name = context.Compilation.AssemblyName ?? string.Empty;
        if (name.EndsWith(".Migrator", StringComparison.Ordinal))
        {
            return;
        }

        Boundary boundary = new(context.Compilation.Assembly);
        context.RegisterSymbolAction(boundary.Symbol, SymbolKind.Field, SymbolKind.Property, SymbolKind.Event, SymbolKind.Method,
            SymbolKind.NamedType);
        context.RegisterOperationAction(boundary.Operation, OperationKind.ObjectCreation, OperationKind.Invocation,
            OperationKind.PropertyReference, OperationKind.FieldReference, OperationKind.TypeOf, OperationKind.VariableDeclarator,
            OperationKind.AnonymousFunction, OperationKind.DeclarationExpression);
    }

    private static bool IsContext(ITypeSymbol type)
    {
        for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (current.Name == "DbContext" && current.ContainingNamespace?.ToDisplayString() == "Microsoft.EntityFrameworkCore")
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFrameworkTypeOfContext(INamedTypeSymbol type)
    {
        string space = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        return (type.Name is "DbSet" && space == "Microsoft.EntityFrameworkCore")
            || (type.Name is "DatabaseFacade" && space == "Microsoft.EntityFrameworkCore.Infrastructure");
    }

    private static bool Declares(INamespaceSymbol space)
    {
        foreach (INamespaceOrTypeSymbol member in space.GetMembers())
        {
            if (member is INamespaceSymbol inner ? Declares(inner) : member is INamedTypeSymbol type && IsContext(type))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class Boundary(IAssemblySymbol assembly)
    {
        private readonly Lazy<bool> _declaresContext = new(() => Declares(assembly.GlobalNamespace));

        public void Symbol(SymbolAnalysisContext context)
        {
            ISymbol symbol = context.Symbol;
            if (symbol.IsImplicitlyDeclared || symbol is IMethodSymbol { AssociatedSymbol: not null })
            {
                return;
            }

            List<ITypeSymbol?> types = [];
            switch (symbol)
            {
                case IFieldSymbol field:
                    types.Add(field.Type);
                    break;
                case IPropertySymbol property:
                    types.Add(property.Type);
                    break;
                case IEventSymbol declared:
                    types.Add(declared.Type);
                    break;
                case IMethodSymbol method:
                    types.Add(method.ReturnType);
                    types.AddRange(method.Parameters.Select(p => p.Type));
                    break;
                case INamedTypeSymbol named:
                    types.Add(named.BaseType);
                    break;
            }

            string? found = Find(types);
            if (found is null)
            {
                return;
            }

            foreach (Location location in symbol.Locations)
            {
                if (location.IsInSource && !SourcePath.IsGenerated(location.SourceTree?.FilePath ?? string.Empty))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Descriptors.ContextBoundary, location, found));
                }
            }
        }

        public void Operation(OperationAnalysisContext context)
        {
            IOperation operation = context.Operation;
            if (SourcePath.IsGenerated(operation.Syntax.SyntaxTree.FilePath))
            {
                return;
            }

            List<ITypeSymbol?> types = [];
            switch (operation)
            {
                case IObjectCreationOperation creation:
                    types.Add(creation.Type);
                    break;
                case IInvocationOperation call:
                    types.Add(call.TargetMethod.ContainingType);
                    types.Add(call.TargetMethod.ReturnType);
                    types.AddRange(call.TargetMethod.TypeArguments);
                    types.Add(call.Instance?.Type);
                    break;
                case IPropertyReferenceOperation property:
                    types.Add(property.Property.Type);
                    types.Add(property.Property.ContainingType);
                    types.Add(property.Instance?.Type);
                    break;
                case IFieldReferenceOperation field:
                    types.Add(field.Field.Type);
                    types.Add(field.Instance?.Type);
                    break;
                case ITypeOfOperation typeOf:
                    types.Add(typeOf.TypeOperand);
                    break;
                case IVariableDeclaratorOperation declarator:
                    types.Add(declarator.Symbol.Type);
                    break;
                case IAnonymousFunctionOperation lambda:
                    types.AddRange(lambda.Symbol.Parameters.Select(p => p.Type));
                    break;
                case IDeclarationExpressionOperation declaration:
                    types.Add(declaration.Type);
                    break;
            }

            string? found = Find(types);
            if (found is not null)
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.ContextBoundary, operation.Syntax.GetLocation(), found));
            }
        }

        private string? Find(List<ITypeSymbol?> types)
        {
            foreach (ITypeSymbol? type in types)
            {
                string? found = Find(type, 0);
                if (found is not null)
                {
                    return found;
                }
            }

            return null;
        }

        private string? Find(ITypeSymbol? type, int depth)
        {
            if (type is null || depth > MaxDepth)
            {
                return null;
            }

            if (type is IArrayTypeSymbol array)
            {
                return Find(array.ElementType, depth + 1);
            }

            if (type is not INamedTypeSymbol named)
            {
                return null;
            }

            if (IsRestricted(named))
            {
                return named.Name;
            }

            foreach (ITypeSymbol argument in named.TypeArguments)
            {
                string? found = Find(argument, depth + 1);
                if (found is not null)
                {
                    return found;
                }
            }

            return null;
        }

        private bool IsRestricted(INamedTypeSymbol type)
        {
            string owner = type.ContainingAssembly?.Name ?? string.Empty;
            bool framework = IsFrameworkTypeOfContext(type)
                || (IsContext(type) && owner.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
            if (framework)
            {
                return !_declaresContext.Value;
            }

            return IsContext(type) && !SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, assembly);
        }
    }
}
