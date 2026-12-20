using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class TextAnalyzerTests
{
    [Theory]
    [InlineData("// note")]
    [InlineData("/* note */")]
    [InlineData("/// <summary>note</summary>")]
    public async Task FlagsEveryComment(string comment)
    {
        string source = $$"""
            namespace Sample.Core;

            {{comment}}
            public static class Sample
            {
            }
            """;
        Assert.Equal(["CR0010"], await AnalyzerRunner.RunAsync(new TextAnalyzer(), source));
    }

    [Fact]
    public async Task FlagsLinesLongerThanTheLimit()
    {
        string name = new('A', 140);
        string source = $$"""
            namespace Sample.Core;

            public static class Sample
            {
                public const string {{name}} = "";
            }
            """;
        Assert.Equal(["CR0011"], await AnalyzerRunner.RunAsync(new TextAnalyzer(), source));
    }

    [Theory]
    [InlineData("Sample", "CR0012")]
    [InlineData("Sample.Tests", null)]
    public async Task FlagsNullForgivingOutsideTests(string assembly, string? id)
    {
        string source = """
            namespace Sample.Core;

            public static class Sample
            {
                public static string Read(string? value)
                {
                    return value!;
                }
            }
            """;
        IReadOnlyList<string> ids = await AnalyzerRunner.RunAsync(new TextAnalyzer(), source, assembly: assembly);
        Assert.Equal(id is null ? [] : [id], ids);
    }

    [Fact]
    public async Task AllowsCleanCode()
    {
        string source = """
            namespace Sample.Core;

            public static class Sample
            {
                public static string Read(string? value)
                {
                    return value ?? string.Empty;
                }
            }
            """;
        Assert.Empty(await AnalyzerRunner.RunAsync(new TextAnalyzer(), source));
    }

    [Theory]
    [InlineData("#pragma warning disable CR0010", true)]
    [InlineData("#pragma warning disable", true)]
    [InlineData("#pragma warning restore CR0010", false)]
    [InlineData("#nullable disable", true)]
    [InlineData("#nullable enable", false)]
    [InlineData("#nullable restore", false)]
    public async Task FlagsDirectivesThatSwitchRulesOff(string directive, bool flagged)
    {
        string source = $$"""
            {{directive}}
            namespace Sample.Core;

            public static class Sample
            {
            }
            """;
        IReadOnlyList<string> ids = await AnalyzerRunner.RunAsync(new TextAnalyzer(), source);
        Assert.Equal(flagged ? ["CR0013"] : [], ids);
    }

    [Theory]
    [InlineData("[System.Diagnostics.CodeAnalysis.SuppressMessage(\"Cat\", \"CA1\")]")]
    [InlineData("[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(\"Cat\", \"CA1\")]")]
    public async Task FlagsSuppressionAttributes(string attribute)
    {
        string source = $$"""
            namespace Sample.Core;

            {{attribute}}
            public static class Sample
            {
            }
            """;
        Assert.Equal(["CR0013"], await AnalyzerRunner.RunAsync(new TextAnalyzer(), source));
    }

    [Theory]
    [InlineData("#if X // why", "#endif", "CR0010")]
    [InlineData("#pragma warning restore CS0618 // why", "", "CR0010")]
    [InlineData("#region Part", "#endregion // x", "CR0010,CR0014")]
    [InlineData("#region Part", "#endregion", "CR0014")]
    public async Task FlagsCommentsAndRegionsInDirectives(string first, string last, string ids)
    {
        string source = $$"""
            namespace Sample.Core;

            {{first}}
            public static class Sample
            {
            }
            {{last}}
            """;
        IReadOnlyList<string> found = await AnalyzerRunner.RunAsync(new TextAnalyzer(), source);
        Assert.Equal(ids.Split(','), found);
    }

    [Theory]
    [InlineData("// hidden")]
    [InlineData("/* hidden */")]
    [InlineData("public static int Hidden = 1; // hidden")]
    public async Task FlagsCommentsInInactiveBranches(string line)
    {
        string source = $$"""
            namespace Sample.Core;

            public static class Sample
            {
            #if DEBUG
                {{line}}
            #endif
            }
            """;
        Assert.Equal(["CR0010"], await AnalyzerRunner.RunAsync(new TextAnalyzer(), source));
    }

    [Fact]
    public async Task IgnoresCommentMarkersInsideLiteralsOfInactiveBranches()
    {
        const string Source = """
            namespace Sample.Core;

            public static class Sample
            {
            #if DEBUG
                public static string Url = "http://x";
                public static char Slash = '/';
            #endif
            }
            """;
        Assert.Empty(await AnalyzerRunner.RunAsync(new TextAnalyzer(), Source));
    }

    [Fact]
    public async Task AllowsDirectivesWithoutComments()
    {
        const string Source = """
            namespace Sample.Core;

            public static class Sample
            {
            #if DEBUG
                public static int Hidden = 1;
            #endif
            }
            """;
        Assert.Empty(await AnalyzerRunner.RunAsync(new TextAnalyzer(), Source));
    }
}
