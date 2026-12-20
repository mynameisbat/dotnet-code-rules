using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotnetBase.CodeRules;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LayoutAnalyzer : DiagnosticAnalyzer
{
    private static readonly string[] DtoSuffixes = ["Dto", "Request", "Query"];
    private static readonly string[] DtoFolderSuffixes = ["Dto", "Result", "Request", "Query"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.FileName,
        Descriptors.Folder,
        Descriptors.DtoName);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(Analyze, SymbolKind.NamedType);
    }

    private static void Analyze(SymbolAnalysisContext context)
    {
        INamedTypeSymbol type = (INamedTypeSymbol)context.Symbol;
        if (type.ContainingType is not null || type.IsImplicitlyDeclared)
        {
            return;
        }

        foreach (Location location in type.Locations)
        {
            string path = location.SourceTree?.FilePath ?? string.Empty;
            if (!location.IsInSource || path.Length == 0 || SourcePath.IsGenerated(path))
            {
                continue;
            }

            string file = Path.GetFileNameWithoutExtension(path);
            CheckFileName(context, type, location, file);
            string[]? folders = SourcePath.HostFolders(path);
            if (folders is not null)
            {
                CheckFolder(context, type, location, file, folders);
            }
        }
    }

    private static void CheckFileName(SymbolAnalysisContext context, INamedTypeSymbol type, Location location, string file)
    {
        bool shared = file.EndsWith("Models", StringComparison.Ordinal) || file.EndsWith("Validators", StringComparison.Ordinal);
        if (!shared && !IsNamedAfter(type, file))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.FileName, location, type.Name, file + ".cs"));
        }
    }

    private static bool IsNamedAfter(INamedTypeSymbol type, string file)
    {
        if (file == type.Name || type.TypeKind == TypeKind.Interface && type.Name == "I" + file)
        {
            return true;
        }

        bool partial = type.DeclaringSyntaxReferences.Length > 1;
        return partial && file.StartsWith(type.Name + ".", StringComparison.Ordinal);
    }

    private static void CheckFolder(SymbolAnalysisContext context, INamedTypeSymbol type, Location location, string file, string[] folders)
    {
        bool isDto = HasSuffix(type.Name, DtoSuffixes);
        bool allowedInDtos = HasSuffix(type.Name, DtoFolderSuffixes);
        if (folders.Length > 0 && folders[0] == "Dtos" && !allowedInDtos && type.TypeKind is TypeKind.Class or TypeKind.Struct)
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.DtoName, location, type.Name));
        }

        string? expected = ExpectedFolder(type.Name, isDto);
        if (expected is null || Matches(expected, folders, file, isDto))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Descriptors.Folder, location, type.Name, expected));
    }

    private static string? ExpectedFolder(string name, bool isDto)
    {
        if (name.EndsWith("Controller", StringComparison.Ordinal))
        {
            return "Controllers/";
        }

        if (name.EndsWith("Worker", StringComparison.Ordinal))
        {
            return "Workers/";
        }

        if (name.EndsWith("Service", StringComparison.Ordinal))
        {
            return "Services/<Feature>/";
        }

        if (name.EndsWith("Validator", StringComparison.Ordinal))
        {
            return "Validators/<Feature>/";
        }

        return isDto ? "Dtos/<Feature>/<Feature>Models.cs" : null;
    }

    private static bool Matches(string expected, string[] folders, string file, bool isDto)
    {
        string root = expected.Substring(0, expected.IndexOf('/'));
        if (!expected.Contains("<Feature>"))
        {
            return folders.Length == 1 && folders[0] == root;
        }

        bool inFeature = folders.Length == 2 && folders[0] == root;
        return isDto ? inFeature && file.EndsWith("Models", StringComparison.Ordinal) : inFeature;
    }

    private static bool HasSuffix(string name, string[] suffixes)
    {
        foreach (string suffix in suffixes)
        {
            if (name.EndsWith(suffix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
