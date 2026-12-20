using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotnetBase.CodeRules;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ApiContractAnalyzer : DiagnosticAnalyzer
{
    private const string DtoBase = "BaseDto";
    private const string QueryBase = "BaseQueryDto";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.CancellationToken,
        Descriptors.ListEnvelope,
        Descriptors.ListQuery,
        Descriptors.StringFilter,
        Descriptors.ResponseBase,
        Descriptors.ServiceEnvelope);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeMethod, SymbolKind.Method);
        context.RegisterSymbolAction(AnalyzeType, SymbolKind.NamedType);
        context.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
    }

    private static void AnalyzeMethod(SymbolAnalysisContext context)
    {
        IMethodSymbol method = (IMethodSymbol)context.Symbol;
        if (method.MethodKind != MethodKind.Ordinary || method.Locations.Length == 0)
        {
            return;
        }

        Location location = method.Locations[0];
        if (SourcePath.IsGenerated(location.SourceTree?.FilePath ?? string.Empty))
        {
            return;
        }

        ITypeSymbol result = method.ReturnType.UnwrapEnvelope();
        if (method.ContainingType.Name.EndsWith("Service", StringComparison.Ordinal) && IsEnvelope(result))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.ServiceEnvelope, location, method.Name));
        }

        if (!IsAction(method))
        {
            return;
        }

        if (!HasParameter(method, "System.Threading.CancellationToken"))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.CancellationToken, location, method.Name));
        }

        if (result is not INamedTypeSymbol { TypeArguments.Length: 1 } envelope)
        {
            return;
        }

        ITypeSymbol item = envelope.TypeArguments[0];
        if (envelope.Name == "ApiResponse" && item.IsSequence())
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.ListEnvelope, location, method.Name));
        }
        else if (envelope.Name == "ApiResponses" && !HasQueryParameter(method))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.ListQuery, location, method.Name));
        }

        if (envelope.Name is "ApiResponse" or "ApiResponses" && IsUnbasedResponse(item))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.ResponseBase, location, item.Name));
        }
    }

    private static void AnalyzeType(SymbolAnalysisContext context)
    {
        INamedTypeSymbol type = (INamedTypeSymbol)context.Symbol;
        bool isResponse = type.TypeKind == TypeKind.Class && !type.IsAbstract && type.Name.EndsWith("Dto", StringComparison.Ordinal);
        if (!isResponse || type.Name == "CreatorDto" || type.IsOrDerivesFrom(DtoBase) || type.IsOrDerivesFrom(QueryBase))
        {
            return;
        }

        foreach (Location location in type.Locations)
        {
            if (SourcePath.IsGenerated(location.SourceTree?.FilePath ?? string.Empty))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.ResponseBase, location, type.Name));
        }
    }

    private static void AnalyzeProperty(SymbolAnalysisContext context)
    {
        IPropertySymbol property = (IPropertySymbol)context.Symbol;
        bool isFilter = property.ContainingType.DerivesFrom(QueryBase) && property.Type.SpecialType == SpecialType.System_String;
        if (!isFilter || property.Name == "Search")
        {
            return;
        }

        foreach (Location location in property.Locations)
        {
            if (SourcePath.IsGenerated(location.SourceTree?.FilePath ?? string.Empty))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.StringFilter, location, property.Name));
        }
    }

    private static bool IsAction(IMethodSymbol method)
    {
        if (method.DeclaredAccessibility != Accessibility.Public || method.IsStatic || !method.ContainingType.DerivesFrom("ControllerBase"))
        {
            return false;
        }

        foreach (AttributeData attribute in method.GetAttributes())
        {
            INamedTypeSymbol? type = attribute.AttributeClass;
            if (type is not null && type.Name.StartsWith("Http", StringComparison.Ordinal)
                && type.ContainingNamespace.ToDisplayString() == "Microsoft.AspNetCore.Mvc")
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsEnvelope(ITypeSymbol type)
    {
        return type.IsOrDerivesFrom("ApiResponse") || type.Name == "ApiResponses";
    }

    private static bool IsUnbasedResponse(ITypeSymbol type)
    {
        return type.TypeKind is TypeKind.Class or TypeKind.Struct
            && type.SpecialType == SpecialType.None
            && type.IsDeclaredInSource()
            && !type.Name.EndsWith("Result", StringComparison.Ordinal)
            && !type.IsSequence()
            && !type.IsOrDerivesFrom(DtoBase);
    }

    private static bool HasParameter(IMethodSymbol method, string typeName)
    {
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (parameter.Type.FullName() == typeName)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasQueryParameter(IMethodSymbol method)
    {
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (parameter.Type.IsOrDerivesFrom(QueryBase))
            {
                return true;
            }
        }

        return false;
    }
}
