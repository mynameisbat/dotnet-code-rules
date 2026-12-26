using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace DotnetBase.CodeRules.Tests;

internal static class AnalyzerRunner
{
    public const string CorePath = "/repo/src/building-blocks/Core/Sample.cs";

    private const string Stubs = """
        namespace Sample.Core
        {
            public abstract class BaseEntity { public System.Guid Id { get; set; } public long No { get; set; } }
            public abstract record BaseDto { public System.Guid Id { get; set; } }
            public sealed record CreatorDto(string Name);
            public class BaseQueryDto { public string OrderBy { get; set; } = ""; }
            public sealed record PagedResult<T>(System.Collections.Generic.List<T> Items);
            public static class PaginationExtensions
            {
                public static System.Threading.Tasks.Task<PagedResult<T>> PageAsync<T>(
                    this System.Linq.IOrderedQueryable<T> source, BaseQueryDto query, System.Threading.CancellationToken ct)
                {
                    throw new System.NotImplementedException();
                }

                public static System.Threading.Tasks.Task<PagedResult<TResult>> PageAsync<TSource, TResult>(
                    this System.Linq.IOrderedQueryable<TSource> source,
                    System.Linq.Expressions.Expression<System.Func<TSource, TResult>> selector,
                    BaseQueryDto query, System.Threading.CancellationToken ct)
                {
                    throw new System.NotImplementedException();
                }
            }

            public static class TextSearchExtensions
            {
                public static System.Linq.IQueryable<T> Search<T>(this System.Linq.IQueryable<T> source, string? term,
                    System.Linq.Expressions.Expression<System.Func<T, string?>> first)
                {
                    return source;
                }
            }

            public static class QueryableExtensions
            {
                public static System.Linq.IOrderedQueryable<T> OrderBy<T>(
                    this System.Linq.IQueryable<T> source, string propertyName, bool isDescending)
                {
                    throw new System.NotImplementedException();
                }
            }

            public class ApiResponse { }
            public class ApiResponse<T> : ApiResponse { public T? Data { get; set; } }
            public class ApiResponses<T> : ApiResponse { }
            public interface IUnitOfWork
            {
                System.Threading.Tasks.Task SaveAsync(System.Threading.CancellationToken ct);
                void SaveChanges();
                System.Threading.Tasks.Task AddAsync<T>(T entity, System.Threading.CancellationToken ct) where T : BaseEntity;
                System.Threading.Tasks.Task AddRangeAsync<T>(System.Collections.Generic.IEnumerable<T> entities,
                    System.Threading.CancellationToken ct) where T : BaseEntity;
                System.Linq.IQueryable<T> GetQuery<T>() where T : BaseEntity;
            }
        }
        """;

    private const string Usings = """
        global using System;
        global using System.Collections.Generic;
        global using System.Linq;
        global using System.Threading;
        global using System.Threading.Tasks;
        global using Microsoft.AspNetCore.Mvc;
        global using Microsoft.EntityFrameworkCore;
        global using Sample.Core;
        """;

    private static readonly MetadataReference[] References = LoadReferences();

    public static async Task<IReadOnlyList<string>> RunAsync(
        DiagnosticAnalyzer analyzer, string source, string path = CorePath, string assembly = "Sample")
    {
        CSharpParseOptions options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source, options, path);
        SyntaxTree[] trees =
        [
            tree,
            CSharpSyntaxTree.ParseText(Stubs, options, "/repo/stubs/Stubs.cs"),
            CSharpSyntaxTree.ParseText(Usings, options, "/repo/stubs/Usings.cs"),
        ];
        CSharpCompilationOptions compileOptions = new(OutputKind.DynamicallyLinkedLibrary,
            nullableContextOptions: NullableContextOptions.Enable);
        CSharpCompilation compilation = CSharpCompilation.Create(assembly, trees, References, compileOptions);
        Diagnostic[] errors = [.. compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)];
        if (errors.Length > 0)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors.Select(e => e.ToString())));
        }

        ImmutableArray<Diagnostic> found = await compilation.WithAnalyzers([analyzer]).GetAnalyzerDiagnosticsAsync();
        return [.. found.Where(d => d.Location.SourceTree == tree).Select(d => d.Id).Order(StringComparer.Ordinal)];
    }

    public static async Task<IReadOnlyList<string>> RunWithSettingsAsync(
        DiagnosticAnalyzer analyzer, string path, bool isTestProject, IReadOnlyDictionary<string, ReportDiagnostic> tree,
        IReadOnlyDictionary<string, ReportDiagnostic> global, IReadOnlyDictionary<string, ReportDiagnostic>? specific = null,
        IReadOnlyDictionary<string, string>? treeOptions = null)
    {
        CSharpParseOptions options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        SyntaxTree[] trees = [CSharpSyntaxTree.ParseText("namespace Sample; public sealed class Marker { }", options, path)];
        CSharpCompilationOptions compileOptions = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            .WithSyntaxTreeOptionsProvider(new FakeSyntaxTreeOptions(tree, global))
            .WithSpecificDiagnosticOptions(specific ?? new Dictionary<string, ReportDiagnostic>());
        CSharpCompilation compilation = CSharpCompilation.Create("Sample", trees, References, compileOptions);
        Dictionary<string, string> values = [];
        if (isTestProject)
        {
            values["build_property.IsTestProject"] = "true";
        }

        AnalyzerOptions analyzerOptions = new([], new FakeConfigProvider(
            new FakeConfigOptions(values), new FakeConfigOptions(treeOptions ?? new Dictionary<string, string>())));
        ImmutableArray<Diagnostic> found = await compilation.WithAnalyzers([analyzer], analyzerOptions).GetAnalyzerDiagnosticsAsync();
        return [.. found.Select(d => d.Id + ":" + d.GetMessage()).Order(StringComparer.Ordinal)];
    }

    public static async Task<IReadOnlyList<string>> RunWithLibraryAsync(
        DiagnosticAnalyzer analyzer, string library, string source, string assembly)
    {
        CSharpParseOptions options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        CSharpCompilation data = CSharpCompilation.Create("Sample.Data", [CSharpSyntaxTree.ParseText(library, options)], References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source, options, CorePath);
        SyntaxTree[] trees =
        [
            tree,
            CSharpSyntaxTree.ParseText(Stubs, options, "/repo/stubs/Stubs.cs"),
            CSharpSyntaxTree.ParseText(Usings, options, "/repo/stubs/Usings.cs"),
        ];
        CSharpCompilation compilation = CSharpCompilation.Create(assembly, trees, [.. References, data.ToMetadataReference()],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Diagnostic[] errors = [.. compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)];
        if (errors.Length > 0)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors.Select(e => e.ToString())));
        }

        ImmutableArray<Diagnostic> found = await compilation.WithAnalyzers([analyzer]).GetAnalyzerDiagnosticsAsync();
        return [.. found.Where(d => d.Location.SourceTree == tree).Select(d => d.Id).Order(StringComparer.Ordinal)];
    }

    public static async Task<IReadOnlyList<string>> RunOnFilesAsync(
        DiagnosticAnalyzer[] analyzers, IReadOnlyList<(string Path, string Source)> files, string assembly)
    {
        CSharpParseOptions options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        List<SyntaxTree> trees = [.. files.Select(f => CSharpSyntaxTree.ParseText(f.Source, options, f.Path))];
        trees.Add(CSharpSyntaxTree.ParseText(Usings + "\nglobal using System.IO;", options, "/repo/stubs/Usings.cs"));
        CSharpCompilationOptions compileOptions = new(OutputKind.DynamicallyLinkedLibrary,
            nullableContextOptions: NullableContextOptions.Enable);
        CSharpCompilation compilation = CSharpCompilation.Create(assembly, trees, References, compileOptions);
        ImmutableArray<Diagnostic> found = await compilation.WithAnalyzers([.. analyzers]).GetAnalyzerDiagnosticsAsync();
        return [.. found.Where(d => d.Location.SourceTree?.FilePath.StartsWith("/repo/stubs/", StringComparison.Ordinal) != true)
            .Select(d => d + " " + d.Location.GetLineSpan().Path).Order(StringComparer.Ordinal)];
    }

    private static MetadataReference[] LoadReferences()
    {
        string paths = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty;
        return [.. paths.Split(Path.PathSeparator).Where(p => p.Length > 0).Select(p => MetadataReference.CreateFromFile(p))];
    }
}
