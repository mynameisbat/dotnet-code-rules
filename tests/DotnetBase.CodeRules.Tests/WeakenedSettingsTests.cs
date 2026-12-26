using Microsoft.CodeAnalysis;

using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class WeakenedSettingsTests
{
    private const string SamplePath = "/repo/src/services/Sample/Sample.cs";

    private static readonly Dictionary<string, ReportDiagnostic> Nothing = [];

    [Fact]
    public async Task SharedValuesReportNothing()
    {
        Assert.Empty(await Run(SharedOptions.All.ToDictionary(option => option.Key, option => option.Value)));
    }

    [Fact]
    public void SharedOptionsComeFromTheGlobalConfig()
    {
        Assert.Contains(new KeyValuePair<string, string>("csharp_prefer_braces", "true"), SharedOptions.All);
        Assert.Contains(new KeyValuePair<string, string>("dotnet_base.max_line_length", "140"), SharedOptions.All);
        Assert.Contains(new KeyValuePair<string, string>("dotnet_naming_rule.locals_camel.severity", "error"), SharedOptions.All);
        Assert.DoesNotContain(SharedOptions.All, option => option.Key.Contains("diagnostic") || option.Key.Contains("global"));
    }

    [Theory]
    [InlineData("csharp_prefer_braces", "false")]
    [InlineData("csharp_prefer_braces", "when_multiline:error")]
    [InlineData("csharp_prefer_braces", "true:none")]
    [InlineData("csharp_prefer_braces", "true : suggestion")]
    [InlineData("dotnet_code_quality_unused_parameters", "non_public")]
    [InlineData("dotnet_naming_rule.members_pascal.severity", "none")]
    [InlineData("dotnet_base.max_line_length", "141")]
    [InlineData("generated_code", "true")]
    public async Task WeakenedSettingIsReported(string key, string value)
    {
        IReadOnlyList<string> found = await Run(new Dictionary<string, string> { [key] = value });
        string message = Assert.Single(found);
        Assert.StartsWith($"CR0016:'{key} = {value}' for '{SamplePath}' weakens the rules", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("csharp_prefer_braces", "true:error")]
    [InlineData("csharp_prefer_braces", "TRUE")]
    [InlineData("dotnet_base.max_line_length", "120")]
    [InlineData("dotnet_base.max_line_length", "off")]
    [InlineData("generated_code", "false")]
    [InlineData("csharp_new_line_before_else", "false")]
    public async Task EqualStricterOrUnrelatedSettingIsFine(string key, string value)
    {
        Assert.Empty(await Run(new Dictionary<string, string> { [key] = value }));
    }

    [Fact]
    public async Task TestProjectsCannotWeakenSettings()
    {
        Dictionary<string, string> options = new() { ["csharp_prefer_braces"] = "false" };
        Assert.Single(await Run(options, isTestProject: true));
    }

    [Theory]
    [InlineData("/repo/src/Data/Migrations/20240101000000_Init.cs")]
    [InlineData("/repo/src/Data/Migrations/Helper.cs")]
    [InlineData("/repo/src/Core/obj/Debug/net10.0/Sample.g.cs")]
    public async Task MigrationsAndBuildOutputMayBeMarkedAsGenerated(string path)
    {
        Assert.Empty(await Run(new Dictionary<string, string> { ["generated_code"] = "true" }, path));
    }

    private static Task<IReadOnlyList<string>> Run(
        Dictionary<string, string> options, string path = SamplePath, bool isTestProject = false)
    {
        return AnalyzerRunner.RunWithSettingsAsync(new SettingsAnalyzer(), path, isTestProject, Nothing, Nothing, treeOptions: options);
    }
}
