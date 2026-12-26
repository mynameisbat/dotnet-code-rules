using System.Text.RegularExpressions;

using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class SettingsGuardTests
{
    private static readonly string[] SkippedFolders = ["bin", "obj", ".git", ".nuget", "graphify-out", "node_modules"];

    private static readonly Regex ProjectSetting = new(
        @"<NoWarn>[^<]*\b(CR|SA|IDE|CS)\d+|<WarningsNotAsErrors>|<TreatWarningsAsErrors>\s*false|<RunAnalyzers>\s*false"
        + @"|<RunAnalyzersDuringBuild>\s*false|<EnforceCodeStyleInBuild>\s*false|<EnableNETAnalyzers>\s*false"
        + "|<CodeAnalysisRuleSet>",
        RegexOptions.IgnoreCase);

    private static readonly Regex Severity = new(
        @"dotnet_diagnostic\.[\w.]+\.severity\s*=\s*(none|silent|suggestion|warning)\b", RegexOptions.IgnoreCase);

    private static readonly Regex GeneratedCode = new(@"generated_code\s*=\s*true", RegexOptions.IgnoreCase);

    [Fact]
    public void ProjectFilesDoNotSwitchRulesOff()
    {
        string root = FindRoot();
        List<string> found = [];
        foreach (string file in Scan(root, "*.csproj", "*.props", "*.targets").Where(f => !IsRulesPackage(root, f)))
        {
            Collect(root, file, ProjectSetting, found);
        }

        AssertNone(found);
    }

    [Fact]
    public void ConfigFilesDoNotSwitchRulesOff()
    {
        string root = FindRoot();
        List<string> found = [];
        foreach (string file in Scan(root, ".editorconfig", "*.globalconfig").Where(f => !IsRulesPackage(root, f)))
        {
            Collect(root, file, Severity, found);
            Collect(root, file, GeneratedCode, found, IsMigrationsGlob);
        }

        AssertNone(found);
    }

    private static void AssertNone(List<string> found)
    {
        string list = string.Join(Environment.NewLine, found);
        Assert.True(found.Count == 0, "Fix the code instead of switching rules off:" + Environment.NewLine + list);
    }

    private static bool IsRulesPackage(string root, string file)
    {
        string relative = Relative(root, file);
        return relative.StartsWith("src/DotnetBase.CodeRules/build/", StringComparison.Ordinal);
    }

    private static bool IsMigrationsGlob(string[] lines, int index)
    {
        for (int previous = index - 1; previous >= 0; previous--)
        {
            string line = lines[previous].Trim();
            if (line.StartsWith('['))
            {
                return line == "[**/Migrations/**.cs]";
            }
        }

        return false;
    }

    private static void Collect(string root, string file, Regex pattern, List<string> found, Func<string[], int, bool>? allowed = null)
    {
        string[] lines = File.ReadAllLines(file);
        for (int index = 0; index < lines.Length; index++)
        {
            if (pattern.IsMatch(lines[index]) && (allowed is null || !allowed(lines, index)))
            {
                found.Add($"{Relative(root, file)}:{index + 1}: {lines[index].Trim()}");
            }
        }
    }

    private static IEnumerable<string> Scan(string root, params string[] patterns)
    {
        return patterns
            .SelectMany(pattern => Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories))
            .Where(file => !Relative(root, file).Split('/').Any(part => SkippedFolders.Contains(part)))
            .Order(StringComparer.Ordinal);
    }

    private static string Relative(string root, string file)
    {
        return Path.GetRelativePath(root, file).Replace('\\', '/');
    }

    private static string FindRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DotnetBase.CodeRules.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("DotnetBase.CodeRules.slnx not found above " + AppContext.BaseDirectory);
    }
}
