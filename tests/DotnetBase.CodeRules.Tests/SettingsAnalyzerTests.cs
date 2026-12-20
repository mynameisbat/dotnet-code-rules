using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;

using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class SettingsAnalyzerTests
{
    private const string SamplePath = "/repo/src/services/Sample/Sample.cs";

    private static readonly string BuildFolder = Path.Combine("src", "DotnetBase.CodeRules", "build");

    private static readonly Dictionary<string, ReportDiagnostic> Nothing = [];

    [Fact]
    public async Task CleanConfigurationReportsNothing()
    {
        IReadOnlyList<string> found = await Run(false, Nothing, Nothing);

        Assert.Empty(found);
    }

    [Fact]
    public async Task LoweredCodeRuleInATreeIsReported()
    {
        Dictionary<string, ReportDiagnostic> tree = new() { ["CR0010"] = ReportDiagnostic.Suppress };

        IReadOnlyList<string> found = await Run(false, tree, Nothing);

        Assert.Single(found);
        Assert.StartsWith("CR0015:'CR0010' is configured below error for '" + SamplePath + "'", found[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoweredCodeRuleInTheGlobalSectionIsReported()
    {
        Dictionary<string, ReportDiagnostic> global = new() { ["CR0011"] = ReportDiagnostic.Warn };

        IReadOnlyList<string> found = await Run(false, Nothing, global);

        Assert.Single(found);
    }

    [Fact]
    public async Task LoweredRuleInSpecificOptionsIsReported()
    {
        Dictionary<string, ReportDiagnostic> specific = new() { ["CR0012"] = ReportDiagnostic.Suppress };

        IReadOnlyList<string> found = await RuleSeverityAsync(false, Nothing, Nothing, specific);

        Assert.Single(found);
    }

    [Fact]
    public async Task LoweredStyleRuleIsReported()
    {
        Dictionary<string, ReportDiagnostic> tree = new()
        {
            ["IDE0005"] = ReportDiagnostic.Hidden,
            ["SA1201"] = ReportDiagnostic.Suppress,
            ["EF1002"] = ReportDiagnostic.Info,
        };

        IReadOnlyList<string> found = await Run(false, tree, Nothing);

        Assert.Equal(3, found.Count);
    }

    [Fact]
    public async Task ErrorSeverityIsFine()
    {
        Dictionary<string, ReportDiagnostic> tree = new()
        {
            ["CR0010"] = ReportDiagnostic.Error,
            ["IDE0005"] = ReportDiagnostic.Error,
        };

        IReadOnlyList<string> found = await Run(false, tree, Nothing);

        Assert.Empty(found);
    }

    [Fact]
    public async Task RelaxedRulesAreAllowedInTestProjects()
    {
        Dictionary<string, ReportDiagnostic> tree = [];
        foreach (string id in RuleCatalog.RelaxedInTests)
        {
            tree[id] = ReportDiagnostic.Suppress;
        }

        IReadOnlyList<string> inTests = await Run(true, tree, Nothing);
        IReadOnlyList<string> inProduction = await Run(false, tree, Nothing);

        Assert.Empty(inTests);
        Assert.Equal(RuleCatalog.RelaxedInTests.Length, inProduction.Count);
    }

    [Fact]
    public async Task OtherRulesStayStrictInTestProjects()
    {
        Dictionary<string, ReportDiagnostic> tree = new() { ["CR0010"] = ReportDiagnostic.Suppress };

        IReadOnlyList<string> found = await Run(true, tree, Nothing);

        Assert.Single(found);
    }

    [Fact]
    public async Task GeneratedPathsAreSkipped()
    {
        Dictionary<string, ReportDiagnostic> tree = new() { ["CR0010"] = ReportDiagnostic.Suppress };

        IReadOnlyList<string> found = await AnalyzerRunner.RunWithSettingsAsync(
            new SettingsAnalyzer(), "/repo/src/services/Sample/obj/Debug/Generated.cs", false, tree, Nothing);

        Assert.Empty(found);
    }

    [Fact]
    public async Task OwnSeverityCannotBeConfigured()
    {
        Assert.Contains(WellKnownDiagnosticTags.NotConfigurable, Descriptors.RuleSeverity.CustomTags);
        Dictionary<string, ReportDiagnostic> tree = new()
        {
            ["CR0015"] = ReportDiagnostic.Suppress,
            ["CR0010"] = ReportDiagnostic.Suppress,
        };

        IReadOnlyList<string> found = await Run(false, tree, Nothing);

        Assert.Equal(2, found.Count);
    }

    [Fact]
    public void ProtectedIdsMatchTheGlobalConfig()
    {
        string root = FindRoot();
        string config = File.ReadAllText(Path.Combine(root, BuildFolder, "DotnetBase.CodeRules.globalconfig"));
        string[] errors = [.. Regex.Matches(config, @"dotnet_diagnostic\.(\w+)\.severity\s*=\s*error")
            .Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal)];

        Assert.Equal(errors, RuleCatalog.ProtectedIds.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void RelaxedIdsMatchTheTestGlobalConfig()
    {
        string root = FindRoot();
        string config = File.ReadAllText(Path.Combine(root, BuildFolder, "DotnetBase.CodeRules.Tests.globalconfig"));
        string[] relaxed = [.. Regex.Matches(config, @"dotnet_diagnostic\.(\w+)\.severity\s*=\s*none")
            .Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal)];

        Assert.Equal(relaxed, RuleCatalog.RelaxedInTests.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void CodeRuleIdsCoverEveryDescriptor()
    {
        Assert.Contains("CR0010", RuleCatalog.CodeRuleIds);
        Assert.Contains("CR0015", RuleCatalog.CodeRuleIds);
        Assert.Contains("CR0045", RuleCatalog.CodeRuleIds);
        Assert.Equal(RuleCatalog.CodeRuleIds.Distinct().Count(), RuleCatalog.CodeRuleIds.Length);
    }

    private static Task<IReadOnlyList<string>> Run(
        bool isTestProject, Dictionary<string, ReportDiagnostic> tree, Dictionary<string, ReportDiagnostic> global)
    {
        return RuleSeverityAsync(isTestProject, tree, global, null);
    }

    private static Task<IReadOnlyList<string>> RuleSeverityAsync(
        bool isTestProject, Dictionary<string, ReportDiagnostic> tree, Dictionary<string, ReportDiagnostic> global,
        Dictionary<string, ReportDiagnostic>? specific)
    {
        return AnalyzerRunner.RunWithSettingsAsync(new SettingsAnalyzer(), SamplePath, isTestProject, tree, global, specific);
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
