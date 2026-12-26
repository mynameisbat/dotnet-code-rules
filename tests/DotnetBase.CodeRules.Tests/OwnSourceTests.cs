using Microsoft.CodeAnalysis.Diagnostics;

using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class OwnSourceTests
{
    [Fact]
    public async Task PackageSourceFollowsItsOwnRules()
    {
        string folder = Path.Combine(FindRepositoryRoot(), "src", "DotnetBase.CodeRules");
        List<(string Path, string Source)> files = [];
        foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
        {
            string normalized = file.Replace('\\', '/');
            if (!normalized.Contains("/obj/") && !normalized.Contains("/bin/"))
            {
                files.Add((normalized, await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)));
            }
        }

        DiagnosticAnalyzer[] analyzers =
        [
            new TextAnalyzer(), new LayoutAnalyzer(), new BannedApiAnalyzer(), new DataAccessAnalyzer(), new ApiContractAnalyzer(),
            new PagingAnalyzer(), new ColumnFunctionAnalyzer(), new ContextBoundaryAnalyzer(),
            new SettingsAnalyzer(), new ExceptionHandlingAnalyzer(),
        ];
        Assert.NotEmpty(files);
        IReadOnlyList<string> found = await AnalyzerRunner.RunOnFilesAsync(analyzers, files, "DotnetBase.CodeRules");
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "DotnetBase.CodeRules.slnx")))
        {
            current = current.Parent;
        }

        return current?.FullName ?? throw new InvalidOperationException("DotnetBase.CodeRules.slnx not found above the test output.");
    }
}
