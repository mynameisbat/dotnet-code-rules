using Xunit;

namespace DotnetBase.CodeRules.Tests;

public sealed class BannedApiAnalyzerTests
{
    [Theory]
    [InlineData("object value = DateTime.UtcNow;", "CR0001")]
    [InlineData("object value = DateTimeOffset.Now;", "CR0001")]
    [InlineData("object? value = Environment.GetEnvironmentVariable(\"X\");", "CR0002")]
    [InlineData("Serilog.Log.Information(\"x\");", "CR0003")]
    [InlineData("Serilog.ILogger logger = Serilog.Log.Logger;", "CR0003")]
    [InlineData("Serilog.Log.Logger.Information(\"x\");", "CR0003")]
    [InlineData("Serilog.ILogger logger = Serilog.Log.ForContext<int>();", "CR0003")]
    [InlineData("Thread.Sleep(1);", "CR0004")]
    [InlineData("Task.Delay(1).Wait();", "CR0004")]
    [InlineData("object value = Task.FromResult(1).Result;", "CR0004")]
    [InlineData("object value = Task.FromResult(1).GetAwaiter().GetResult();", "CR0004")]
    public async Task FlagsBannedApi(string statement, string id)
    {
        IReadOnlyList<string> ids = await AnalyzerRunner.RunAsync(new BannedApiAnalyzer(), Body("Sample.App", statement));
        Assert.Equal([id], ids);
    }

    [Theory]
    [InlineData("Sample.App", "object value = TimeProvider.System.GetUtcNow();")]
    [InlineData("Sample.App", "object value = DateTime.MinValue;")]
    [InlineData("Sample.App", "Serilog.Log.Logger = new Serilog.LoggerConfiguration().CreateLogger();")]
    public async Task AllowsReplacements(string space, string statement)
    {
        Assert.Empty(await AnalyzerRunner.RunAsync(new BannedApiAnalyzer(), Body(space, statement)));
    }

    [Theory]
    [InlineData("/repo/src/building-blocks/DotnetBase.Core/Extensions/Configuration/Sample.cs", 0)]
    [InlineData("/repo/src/building-blocks/DotnetBase.Core/Extensions/Secrets/Sample.cs", 0)]
    [InlineData("/repo/src/building-blocks/DotnetBase.Core/Extensions/Other/Sample.cs", 1)]
    [InlineData("/repo/src/services/Foo/Configuration/Sample.cs", 1)]
    public async Task ExemptsEnvironmentReadsByPathNotNamespace(string path, int count)
    {
        string source = Body("Foo.Configuration", "object? value = Environment.GetEnvironmentVariable(\"X\");");
        IReadOnlyList<string> ids = await AnalyzerRunner.RunAsync(new BannedApiAnalyzer(), source, path);
        Assert.Equal(count, ids.Count);
    }

    [Fact]
    public async Task AllowsBlockingInsideConfigurationProviderLoad()
    {
        const string Source = """
            namespace Sample.App;

            public sealed class Provider : Microsoft.Extensions.Configuration.ConfigurationProvider
            {
                public override void Load()
                {
                    Task.Delay(1).GetAwaiter().GetResult();
                }
            }
            """;
        Assert.Empty(await AnalyzerRunner.RunAsync(new BannedApiAnalyzer(), Source));
    }

    private static string Body(string space, string statement)
    {
        return $$"""
            namespace {{space}};

            public static class Sample
            {
                public static void Run()
                {
                    {{statement}}
                }
            }
            """;
    }
}
